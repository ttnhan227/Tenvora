import 'dart:convert';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tenvora_mobile/core/network/api_client.dart';
import 'package:tenvora_mobile/core/storage/session_store.dart';
import 'package:tenvora_mobile/data/tenvora_repository.dart';
import 'package:tenvora_mobile/domain/models.dart';
import 'package:tenvora_mobile/state/app_controller.dart';
import 'package:tenvora_mobile/ui/business/customers_screen.dart';
import 'package:tenvora_mobile/ui/business/sales_screen.dart';
import 'package:tenvora_mobile/ui/widgets/receipt_photo.dart';

class _UxPolishFakeRepository extends TenvoraRepository {
  _UxPolishFakeRepository(SessionStore store) : super(ApiClient(store));

  Map<String, dynamic>? lastSalePayload;
  int paymentCalls = 0;

  @override
  Future<List<Customer>> allCustomers() async => [
    Customer.fromJson({
      'id': 'cust-1',
      'name': 'Chị Lan',
      'currency': 'VND',
      'outstandingBalance': 200000,
    }),
  ];

  @override
  Future<List<Product>> allProducts() async => [
    Product.fromJson({
      'id': 'prod-1',
      'name': 'Cà phê',
      'unit': 'kg',
      'defaultPrice': 100000,
      'stockQuantity': 10,
      'trackInventory': true,
      'currency': 'VND',
    }),
  ];

  @override
  Future<PagedResult<Customer>> customers({
    String search = '',
    String? status,
    int page = 1,
    int pageSize = 20,
    bool? hasBalance,
    String? sort,
  }) async => PagedResult(
    items: [
      Customer.fromJson({
        'id': 'cust-debt',
        'name': 'Anh Minh',
        'currency': 'VND',
        'outstandingBalance': 200000,
        'salesCount': 2,
      }),
    ],
    totalCount: 1,
    page: 1,
    totalPages: 1,
    totalOutstanding: 200000,
  );

  @override
  Future<PagedResult<Sale>> sales({
    String search = '',
    String? customerId,
    int page = 1,
    int pageSize = 20,
    DateTime? from,
    DateTime? to,
  }) async => const PagedResult(
    items: [],
    totalCount: 0,
    page: 1,
    totalPages: 1,
  );

  @override
  Future<Sale> createSale(Map<String, dynamic> input) async {
    lastSalePayload = input;
    return Sale.fromJson({
      'id': 'sale-1',
      'saleNumber': 'SALE-0001',
      'customerId': input['customerId'] ?? 'walkin',
      'customerName': 'Walk-in',
      'currency': 'VND',
      'totalAmount': 100000,
      'paidAmount': 100000,
      'outstandingBalance': 0,
      'paymentStatus': 'Paid',
      'status': 'Posted',
      'soldAt': '2026-12-20T08:00:00Z',
    });
  }

  @override
  Future<Json> recordCustomerPayment(String customerId, Json input) async {
    paymentCalls++;
    return {'status': 'ok'};
  }
}

void main() {
  AppController buildApp(_UxPolishFakeRepository repo, SessionStore store) =>
      AppController(repository: repo, sessionStore: store)
        ..initializing = false
        ..user = UserProfile.fromJson({
          'id': 'owner-1',
          'tenantId': 't1',
          'email': 'owner@example.test',
          'role': 'TenantAdmin',
          'preferredCurrency': 'VND',
        });

  testWidgets('SaleFormScreen defaults new sales to walk-in guest', (
    tester,
  ) async {
    final store = SessionStore();
    final repo = _UxPolishFakeRepository(store);
    final app = buildApp(repo, store);

    await tester.pumpWidget(
      AppScope(
        controller: app,
        child: const MaterialApp(home: SaleFormScreen()),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('Walk-in sales must be paid in full.'), findsOneWidget);
  });

  testWidgets(
    'CustomersScreen shows inline Collect button and validates overpayment bounds',
    (tester) async {
      final store = SessionStore();
      final repo = _UxPolishFakeRepository(store);
      final app = buildApp(repo, store);

      await tester.pumpWidget(
        AppScope(
          controller: app,
          child: const MaterialApp(home: CustomersScreen()),
        ),
      );
      await tester.pumpAndSettle();

      final collectBtn = find.text('Collect');
      expect(collectBtn, findsOneWidget);
      await tester.tap(collectBtn);
      await tester.pumpAndSettle();

      // Enter an amount exceeding the 200,000 balance
      await tester.enterText(
        find.widgetWithText(TextField, 'Amount'),
        '300000',
      );
      await tester.tap(find.text('Record'));
      await tester.pumpAndSettle();

      expect(
        find.text('Amount cannot exceed the balance due.'),
        findsOneWidget,
      );
      expect(repo.paymentCalls, 0);
    },
  );

  testWidgets(
    'SalesScreen displays search-empty message when search returns no results',
    (tester) async {
      final store = SessionStore();
      final repo = _UxPolishFakeRepository(store);
      final app = buildApp(repo, store);

      await tester.pumpWidget(
        AppScope(
          controller: app,
          child: const MaterialApp(home: SalesScreen()),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.text('No sales yet'), findsOneWidget);

      await tester.enterText(find.byType(TextField).first, 'missing-order');
      await tester.testTextInput.receiveAction(TextInputAction.done);
      await tester.pumpAndSettle();

      expect(find.text('No matching sales found'), findsOneWidget);
      expect(find.text('Clear search'), findsOneWidget);
    },
  );

  testWidgets('ReceiptPhoto renders Remove photo and calls onRemove', (
    tester,
  ) async {
    final removed = ValueNotifier(false);
    final dataUrl =
        'data:image/png;base64,${base64Encode(base64Decode('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg=='))}';

    await tester.pumpWidget(
      MaterialApp(
        home: Scaffold(
          body: ReceiptPhoto(
            value: dataUrl,
            onRemove: () => removed.value = true,
          ),
        ),
      ),
    );

    final removeBtn = find.text('Remove photo');
    expect(removeBtn, findsOneWidget);
    await tester.tap(removeBtn);
    await tester.pump();

    expect(removed.value, isTrue);
  });
}
