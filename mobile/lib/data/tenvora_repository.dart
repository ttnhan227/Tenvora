import 'dart:async';
import 'dart:convert';
import 'dart:io';

import 'package:flutter/foundation.dart';
import 'package:uuid/uuid.dart';
import 'package:crypto/crypto.dart';
import 'package:shared_preferences/shared_preferences.dart';

import '../core/network/api_client.dart';
import '../domain/models.dart';

class TenvoraRepository {
  TenvoraRepository(this._api);

  final ApiClient _api;
  final ValueNotifier<int> changes = ValueNotifier(0);
  final ValueNotifier<bool> isOfflineCache = ValueNotifier(false);
  void _changed() => changes.value++;
  static const _uuid = Uuid();
  static const _readCachePrefix = 'tenvora_read_cache_v1_';
  String? _cacheTenantId;

  void setCacheTenant(String? tenantId) {
    final normalized = tenantId?.trim();
    if (_cacheTenantId != null &&
        normalized != null &&
        normalized.isNotEmpty &&
        _cacheTenantId != normalized) {
      unawaited(clearReadCache());
    }
    _cacheTenantId =
        (normalized != null && normalized.isNotEmpty) ? normalized : null;
  }

  String get _cacheScope =>
      (_cacheTenantId != null && _cacheTenantId!.isNotEmpty)
          ? _cacheTenantId!
          : _api.sessionScope;

  String _cacheKey(String bucket) => '$_readCachePrefix${_cacheScope}_$bucket';

  bool _isNetworkError(Object error) {
    if (error is SocketException || error is TimeoutException) return true;
    if (error is ApiFailure && error.statusCode == null) return true;
    return false;
  }

  Future<void> _writeReadCache(String bucket, Object payload) async {
    try {
      final prefs = await SharedPreferences.getInstance();
      await prefs.setString(_cacheKey(bucket), jsonEncode(payload));
    } catch (_) {
      // Best-effort local read cache must never block a live response.
    }
  }

  Future<Json?> _readCache(String bucket) async {
    try {
      final prefs = await SharedPreferences.getInstance();
      final raw = prefs.getString(_cacheKey(bucket));
      if (raw == null || raw.isEmpty) return null;
      final decoded = jsonDecode(raw);
      return decoded is Map ? Json.from(decoded) : null;
    } catch (_) {
      return null;
    }
  }

  Future<void> clearReadCache({String? tenantId}) async {
    isOfflineCache.value = false;
    try {
      final prefs = await SharedPreferences.getInstance();
      final prefix =
          (tenantId != null && tenantId.trim().isNotEmpty)
              ? '$_readCachePrefix${tenantId.trim()}_'
              : _readCachePrefix;
      final keys = prefs.getKeys().where((k) => k.startsWith(prefix)).toList();
      for (final key in keys) {
        await prefs.remove(key);
      }
    } catch (_) {
      // Ignore storage errors during cleanup.
    }
  }

  final Map<String, String> _pendingWrites = {};
  Future<SharedPreferences>? _pendingStore;
  Future<SharedPreferences> _loadPending() => _pendingStore ??= _readPending();
  Future<SharedPreferences> _readPending() async {
    final prefs = await SharedPreferences.getInstance();
    final stored = prefs.getString('tenvora_pending_writes');
    if (stored != null) {
      final entries = jsonDecode(stored) as Map<String, dynamic>;
      _pendingWrites.addAll(
        entries.map((key, value) => MapEntry(key, value as String)),
      );
    }
    return prefs;
  }

  Object? _canonical(Object? value) {
    if (value is Map) {
      final keys = value.keys.cast<String>().toList()..sort();
      return {for (final key in keys) key: _canonical(value[key])};
    }
    if (value is List) return value.map(_canonical).toList();
    return value;
  }

  Future<dynamic> _financialPost(String path, {required Object? data}) async {
    final scope = _api.sessionScope;
    final fingerprint =
        '$scope:${sha256.convert(utf8.encode('$path:${jsonEncode(_canonical(data))}'))}';
    final prefs = await _loadPending();
    final key = _pendingWrites.putIfAbsent(fingerprint, _uuid.v4);
    if (!await prefs.setString(
      'tenvora_pending_writes',
      jsonEncode(_pendingWrites),
    )) {
      throw const ApiFailure(
        'Could not save a safe retry ID. Please try again.',
      );
    }
    if (_api.sessionScope != scope) {
      throw const ApiFailure('Your account changed. Open the form again.');
    }
    try {
      final result = await _api.post(
        path,
        data: data,
        headers: {'Idempotency-Key': key},
      );
      _changed();
      _pendingWrites.remove(fingerprint);
      try {
        await prefs.setString(
          'tenvora_pending_writes',
          jsonEncode(_pendingWrites),
        );
      } catch (_) {
        // A confirmed server success must not be presented as an uncertain write.
        // A stale persisted retry ID remains safe through server idempotency.
      }
      return result;
    } on ApiFailure catch (failure) {
      final status = failure.statusCode;
      if (status != null &&
          status >= 400 &&
          status < 500 &&
          status != 408 &&
          status != 429) {
        _pendingWrites.remove(fingerprint);
        await prefs.setString(
          'tenvora_pending_writes',
          jsonEncode(_pendingWrites),
        );
        rethrow;
      }
      throw ApiFailure(
        'Could not confirm whether this was saved. Check your records; retrying the same details uses the original request ID.',
        statusCode: status,
      );
    }
  }

  Future<dynamic> _write(Future<dynamic> Function() request) async {
    final result = await request();
    _changed();
    return result;
  }

  List<Json> _items(Json body, [String key = 'value']) {
    final raw = body[key];
    return raw is List
        ? raw.whereType<Map>().map((item) => Json.from(item)).toList()
        : <Json>[];
  }

  Future<AuthSession> login(String email, String password) async =>
      AuthSession.fromJson(
        await _api.post(
          '/auth/login',
          data: {'email': email.trim(), 'password': password},
        ),
      );

  Future<AuthSession> register(
    String company,
    String email,
    String password,
    String currency,
  ) async => AuthSession.fromJson(
    await _api.post(
      '/auth/register',
      data: {
        'companyName': company.trim(),
        'email': email.trim(),
        'password': password,
        'baseCurrency': currency,
      },
    ),
  );

  Future<AuthSession> googleLogin(String idToken) async => AuthSession.fromJson(
    await _api.post('/auth/google', data: {'credential': idToken}),
  );

  Future<UserProfile> profile() async =>
      UserProfile.fromJson(await _api.get('/auth/me'));

  Future<void> deleteAccount(String email) async {
    await _api.post(
      '/account/delete',
      data: {'confirmationEmail': email.trim()},
    );
  }

  Future<void> logout(String? refreshToken) async {
    if (refreshToken != null) {
      await _api.post('/auth/logout', data: {'refreshToken': refreshToken});
    }
  }

  Future<UserProfile> completeOnboarding(Json input) async =>
      UserProfile.fromJson(await _api.post('/auth/onboarding', data: input));

  Future<UserProfile> updateSettings(Json input) async =>
      UserProfile.fromJson(await _api.put('/auth/settings', data: input));

  Future<void> setPassword({
    String? currentPassword,
    required String newPassword,
  }) async {
    await _api.post(
      '/auth/set-password',
      data: {'currentPassword': currentPassword, 'newPassword': newPassword},
    );
  }

  Future<Dashboard> dashboard({
    String period = 'today',
    DateTime? from,
    DateTime? to,
  }) async {
    final cacheable = from == null && to == null;
    final bucket = 'dashboard_$period';
    try {
      final body = await _api.get(
        '/business-dashboard',
        query: {
          'period': (from != null || to != null) ? 'custom' : period,
          if (from != null) 'from': from.toUtc().toIso8601String(),
          if (to != null) 'to': to.toUtc().toIso8601String(),
        },
      );
      isOfflineCache.value = false;
      if (cacheable) {
        await _writeReadCache(bucket, body);
      }
      return Dashboard.fromJson(body);
    } catch (error) {
      if (cacheable && _isNetworkError(error)) {
        final cached = await _readCache(bucket);
        if (cached != null) {
          isOfflineCache.value = true;
          return Dashboard.fromJson(cached);
        }
      }
      rethrow;
    }
  }

  Future<PagedResult<Customer>> customers({
    String search = '',
    int page = 1,
    String? status = 'Active',
    bool? hasBalance,
    String? sort,
  }) async {
    final cacheable =
        search.trim().isEmpty &&
        page == 1 &&
        status == 'Active' &&
        hasBalance == null &&
        (sort == null || sort.isEmpty);
    const bucket = 'customers_default';
    PagedResult<Customer> parse(Json body) => PagedResult(
      items: _items(body, 'items').map(Customer.fromJson).toList(),
      totalCount: jsonInt(body['totalCount']),
      page: jsonInt(body['page']),
      totalPages: jsonInt(body['totalPages']),
      totalOutstanding:
          body['totalOutstanding'] != null
              ? jsonDouble(body['totalOutstanding'])
              : null,
    );
    try {
      final body = await _api.get(
        '/customers',
        query: {
          'search': search.isEmpty ? null : search,
          'status': status,
          'page': page,
          'pageSize': 20,
          if (hasBalance != null) 'hasBalance': hasBalance,
          if (sort != null && sort.isNotEmpty) 'sort': sort,
        },
      );
      isOfflineCache.value = false;
      if (cacheable) {
        await _writeReadCache(bucket, body);
      }
      return parse(body);
    } catch (error) {
      if (cacheable && _isNetworkError(error)) {
        final cached = await _readCache(bucket);
        if (cached != null) {
          isOfflineCache.value = true;
          return parse(cached);
        }
      }
      rethrow;
    }
  }

  Future<List<Customer>> allCustomers() async =>
      _items(
        await _api.get('/customers', query: {'status': 'Active'}),
      ).map(Customer.fromJson).toList();

  Future<Json> customerDetail(String id) async =>
      await _api.get('/customers/$id/history');

  Future<Customer> createCustomer(Json input) async {
    final result = Customer.fromJson(
      await _write(() => _api.post('/customers', data: input)),
    );
    return result;
  }

  Future<Customer> updateCustomer(String id, Json input) async =>
      Customer.fromJson(
        await _write(() => _api.put('/customers/$id', data: input)),
      );
  Future<void> deleteCustomer(String id) async {
    await _write(() => _api.delete('/customers/$id'));
  }

  Future<Json> customerStatement(
    String id, {
    DateTime? from,
    DateTime? to,
  }) async => await _api.get(
    '/customers/$id/statement',
    query: {'from': from?.toIso8601String(), 'to': to?.toIso8601String()},
  );

  Future<Json> recordCustomerPayment(String id, Json input) async =>
      await _financialPost('/customers/$id/payments', data: input);

  Future<PagedResult<Product>> products({
    String search = '',
    int page = 1,
    bool? active = true,
    String? stock,
    String? category,
  }) async {
    final cacheable =
        search.trim().isEmpty &&
        page == 1 &&
        active == true &&
        (stock == null || stock.isEmpty) &&
        (category == null || category.isEmpty);
    const bucket = 'products_default';
    PagedResult<Product> parse(Json body) => PagedResult(
      items: _items(body, 'items').map(Product.fromJson).toList(),
      totalCount: jsonInt(body['totalCount']),
      page: jsonInt(body['page']),
      totalPages: jsonInt(body['totalPages']),
    );
    try {
      final body = await _api.get(
        '/products',
        query: {
          'search': search.isEmpty ? null : search,
          'active': active,
          'stock': stock,
          if (category != null && category.isNotEmpty) 'category': category,
          'page': page,
          'pageSize': 20,
        },
      );
      isOfflineCache.value = false;
      if (cacheable) {
        await _writeReadCache(bucket, body);
      }
      return parse(body);
    } catch (error) {
      if (cacheable && _isNetworkError(error)) {
        final cached = await _readCache(bucket);
        if (cached != null) {
          isOfflineCache.value = true;
          return parse(cached);
        }
      }
      rethrow;
    }
  }

  Future<List<String>> productCategories() async {
    final body = await _api.get('/products/categories');
    final raw = body['value'];
    if (raw is List) {
      return raw.map((e) => '$e'.trim()).where((e) => e.isNotEmpty).toList();
    }
    return const <String>[];
  }

  Future<List<Product>> allProducts() async =>
      _items(
        await _api.get('/products', query: {'active': true}),
      ).map(Product.fromJson).toList();
  Future<Json> _withUploadedImage(Json input, String key, String folder) async {
    final raw = input[key];
    if (raw is! String) return input;
    final trimmed = raw.trim();
    if (!trimmed.startsWith('data:')) return input;
    final uploadedUrl = await _api.uploadMediaDataUrl(trimmed, folder: folder);
    return {...input, key: uploadedUrl};
  }

  Future<Product> createProduct(Json input) async {
    final payload = await _withUploadedImage(input, 'imageDataUrl', 'products');
    return Product.fromJson(
      await _write(() => _api.post('/products', data: payload)),
    );
  }

  Future<Product> updateProduct(String id, Json input) async {
    final payload = await _withUploadedImage(input, 'imageDataUrl', 'products');
    return Product.fromJson(
      await _write(() => _api.put('/products/$id', data: payload)),
    );
  }

  Future<void> deleteProduct(String id) async {
    await _write(() => _api.delete('/products/$id'));
  }

  Future<Json> adjustStock(Json input) async =>
      await _financialPost('/products/adjustments', data: input);
  Future<List<Json>> stockAdjustments([String? productId]) async => _items(
    await _api.get('/products/adjustments', query: {'productId': productId}),
  );
  Future<List<Json>> productMovements(String productId) async =>
      _items(await _api.get('/products/$productId/movements'));

  Future<PagedResult<Sale>> sales({String search = '', int page = 1}) async {
    final body = await _api.get(
      '/sales',
      query: {
        'search': search.isEmpty ? null : search,
        'page': page,
        'pageSize': 20,
      },
    );
    return PagedResult(
      items: _items(body, 'items').map(Sale.fromJson).toList(),
      totalCount: jsonInt(body['totalCount']),
      page: jsonInt(body['page']),
      totalPages: jsonInt(body['totalPages']),
    );
  }

  Future<List<Sale>> allSales({String? from, String? to}) async =>
      _items(
        await _api.get('/sales', query: {'from': from, 'to': to}),
      ).map(Sale.fromJson).toList();
  Future<Sale> sale(String id) async =>
      Sale.fromJson(await _api.get('/sales/$id'));
  Future<Sale> createSale(Json input) async =>
      Sale.fromJson(await _financialPost('/sales', data: input));
  Future<Sale> recordSalePayment(String id, Json input) async =>
      Sale.fromJson(await _financialPost('/sales/$id/payments', data: input));
  Future<Sale> reverseSalePayment(
    String saleId,
    String paymentId,
    String reason,
  ) async => Sale.fromJson(
    await _financialPost(
      '/sales/$saleId/payments/$paymentId/reverse',
      data: {'reason': reason},
    ),
  );
  Future<Sale> voidSale(
    String id, {
    required bool reversePayments,
    String? reason,
  }) async => Sale.fromJson(
    await _financialPost(
      '/sales/$id/void',
      data: {'reversePayments': reversePayments, 'reason': reason},
    ),
  );
  Future<Sale> correctSale(String id, Json input) async =>
      Sale.fromJson(await _financialPost('/sales/$id/correct', data: input));
  Future<SaleReturn> createSaleReturn(String saleId, Json input) async =>
      SaleReturn.fromJson(
        await _financialPost('/sales/$saleId/returns', data: input),
      );
  Future<DebtAgingReport> debtAging() async =>
      DebtAgingReport.fromJson(await _api.get('/reports/debt-aging'));
  Future<Json> reverseCustomerPaymentBatch(
    String customerId,
    String batchId, {
    String? reason,
  }) async => await _financialPost(
    '/customers/$customerId/payment-batches/$batchId/reverse',
    data: {'reason': reason},
  );

  Future<PagedResult<Supplier>> suppliers({
    String search = '',
    int page = 1,
    String? status = 'Active',
    bool? hasBalance,
    String? sort,
  }) async {
    final body = await _api.get(
      '/suppliers',
      query: {
        'search': search.isEmpty ? null : search,
        'status': status,
        'page': page,
        'pageSize': 20,
        if (hasBalance != null) 'hasBalance': hasBalance,
        if (sort != null && sort.isNotEmpty) 'sort': sort,
      },
    );
    return PagedResult(
      items: _items(body, 'items').map(Supplier.fromJson).toList(),
      totalCount: jsonInt(body['totalCount']),
      page: jsonInt(body['page']),
      totalPages: jsonInt(body['totalPages']),
      totalOutstanding:
          body['totalOutstanding'] != null
              ? jsonDouble(body['totalOutstanding'])
              : null,
    );
  }

  Future<List<Supplier>> allSuppliers() async =>
      _items(
        await _api.get('/suppliers', query: {'status': 'Active'}),
      ).map(Supplier.fromJson).toList();
  Future<Json> supplierDetail(String id) async =>
      await _api.get('/suppliers/$id/history');
  Future<Supplier> createSupplier(Json input) async => Supplier.fromJson(
    await _write(() => _api.post('/suppliers', data: input)),
  );
  Future<Supplier> updateSupplier(String id, Json input) async =>
      Supplier.fromJson(
        await _write(() => _api.put('/suppliers/$id', data: input)),
      );
  Future<void> deleteSupplier(String id) async {
    await _write(() => _api.delete('/suppliers/$id'));
  }

  Future<Json> supplierStatement(
    String id, {
    DateTime? from,
    DateTime? to,
  }) async => await _api.get(
    '/suppliers/$id/statement',
    query: {'from': from?.toIso8601String(), 'to': to?.toIso8601String()},
  );

  Future<Json> recordSupplierPayment(String id, Json input) async =>
      await _financialPost('/suppliers/$id/payments', data: input);

  Future<PagedResult<Purchase>> purchases({
    String search = '',
    int page = 1,
  }) async {
    final body = await _api.get(
      '/purchases',
      query: {
        'search': search.isEmpty ? null : search,
        'page': page,
        'pageSize': 20,
      },
    );
    return PagedResult(
      items: _items(body, 'items').map(Purchase.fromJson).toList(),
      totalCount: jsonInt(body['totalCount']),
      page: jsonInt(body['page']),
      totalPages: jsonInt(body['totalPages']),
    );
  }

  Future<List<Purchase>> allPurchases({String? from, String? to}) async =>
      _items(
        await _api.get('/purchases', query: {'from': from, 'to': to}),
      ).map(Purchase.fromJson).toList();
  Future<Purchase> purchase(String id) async =>
      Purchase.fromJson(await _api.get('/purchases/$id'));
  Future<Purchase> createPurchase(Json input) async {
    final payload = await _withUploadedImage(
      input,
      'invoiceImageDataUrl',
      'purchases',
    );
    return Purchase.fromJson(await _financialPost('/purchases', data: payload));
  }

  Future<Purchase> recordPurchasePayment(String id, Json input) async =>
      Purchase.fromJson(
        await _financialPost('/purchases/$id/payments', data: input),
      );
  Future<Purchase> reversePurchasePayment(
    String purchaseId,
    String paymentId,
    String reason,
  ) async => Purchase.fromJson(
    await _financialPost(
      '/purchases/$purchaseId/payments/$paymentId/reverse',
      data: {'reason': reason},
    ),
  );
  Future<Purchase> voidPurchase(
    String id, {
    required bool reversePayments,
    String? reason,
  }) async => Purchase.fromJson(
    await _financialPost(
      '/purchases/$id/void',
      data: {'reversePayments': reversePayments, 'reason': reason},
    ),
  );
  Future<Purchase> correctPurchase(String id, Json input) async {
    final payload = await _withUploadedImage(
      input,
      'invoiceImageDataUrl',
      'purchases',
    );
    return Purchase.fromJson(
      await _financialPost('/purchases/$id/correct', data: payload),
    );
  }

  Future<PagedResult<Expense>> expenses({
    String search = '',
    int page = 1,
  }) async {
    final body = await _api.get(
      '/business-expenses',
      query: {
        'search': search.isEmpty ? null : search,
        'page': page,
        'pageSize': 20,
      },
    );
    return PagedResult(
      items: _items(body, 'items').map(Expense.fromJson).toList(),
      totalCount: jsonInt(body['totalCount']),
      page: jsonInt(body['page']),
      totalPages: jsonInt(body['totalPages']),
    );
  }

  Future<List<Expense>> allExpenses({String? from, String? to}) async =>
      _items(
        await _api.get('/business-expenses', query: {'from': from, 'to': to}),
      ).map(Expense.fromJson).toList();
  Future<Expense> createExpense(Json input) async {
    final payload = await _withUploadedImage(
      input,
      'receiptImageDataUrl',
      'expenses',
    );
    return Expense.fromJson(
      await _financialPost('/business-expenses', data: payload),
    );
  }

  Future<Expense> updateExpense(String id, Json input) async {
    final payload = await _withUploadedImage(
      input,
      'receiptImageDataUrl',
      'expenses',
    );
    return Expense.fromJson(
      await _write(() => _api.put('/business-expenses/$id', data: payload)),
    );
  }

  Future<void> deleteExpense(String id) async {
    await _write(() => _api.delete('/business-expenses/$id'));
  }

  Future<Json> agentChat(String message, {String? conversationId}) async =>
      await _api.post(
        '/ai/assistant/agent-chat',
        data: {'message': message, 'conversationId': conversationId},
      );
  Future<void> reportAiMessage(String id, String reason) async {
    await _api.post(
      '/ai-feedback/messages/$id/report',
      data: {'reason': reason},
    );
  }

  Future<List<Json>> conversations() async =>
      _items(await _api.get('/ai/assistant/conversations'));
  Future<Json> conversation(String id) async =>
      await _api.get('/ai/assistant/conversations/$id');
  Future<Json> confirmAction(String id, bool confirmed) async =>
      confirmAiAction(id, confirmed: confirmed);

  Future<Json> analyzeCapture({
    required String dataUrl,
    String? docTypeHint,
    String? rawText,
  }) async => await _api.post(
    '/capture/analyze',
    data: {
      'dataUrl': dataUrl,
      if (docTypeHint != null && docTypeHint.isNotEmpty)
        'documentTypeHint': docTypeHint,
      if (rawText != null && rawText.isNotEmpty) 'rawText': rawText,
    },
  );

  Future<Json> confirmAiAction(
    String actionId, {
    Map<String, dynamic>? overrides,
    bool confirmed = true,
  }) async {
    final result = await _api.post(
      '/ai/assistant/actions/$actionId/confirm',
      data: {
        'confirmed': confirmed,
        if (overrides != null && overrides.isNotEmpty) 'input': overrides,
      },
    );
    if (result['status'] == 'Executed') _changed();
    return result;
  }

  Future<void> deleteConversation(String id) async {
    await _api.delete('/ai/assistant/conversations/$id');
  }

  Future<List<AdminUser>> users() async =>
      _items(await _api.get('/admin/users')).map(AdminUser.fromJson).toList();
  Future<AdminUser> createUser(Json input) async =>
      AdminUser.fromJson(await _api.post('/admin/users', data: input));
  Future<void> toggleUser(String id) async {
    await _api.patch('/admin/users/$id/toggle-active');
  }

  Future<List<AuditEntry>> audit({
    String? entityType,
    String? entityId,
  }) async =>
      _items(
        await _api.get(
          '/audit',
          query: {'entityType': entityType, 'entityId': entityId, 'limit': 100},
        ),
      ).map(AuditEntry.fromJson).toList();
}
