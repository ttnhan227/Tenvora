import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tenvora_mobile/core/network/api_client.dart';
import 'package:tenvora_mobile/core/storage/session_store.dart';
import 'package:tenvora_mobile/data/tenvora_repository.dart';
import 'package:tenvora_mobile/domain/models.dart';
import 'package:tenvora_mobile/state/app_controller.dart';
import 'package:tenvora_mobile/ui/business/products_screen.dart';
import 'package:tenvora_mobile/ui/management/management_screens.dart';

class _FakeConcurrencyRepository extends TenvoraRepository {
  _FakeConcurrencyRepository(SessionStore store) : super(ApiClient(store));

  String? lastUpdatedProductId;
  Json? lastUpdatedProductInput;

  Product? stubProduct;

  @override
  Future<PagedResult<Product>> products({
    String search = '',
    int page = 1,
    bool? active = true,
    String? stock,
    String? category,
  }) async => PagedResult(
    items: stubProduct == null ? const [] : [stubProduct!],
    totalCount: stubProduct == null ? 0 : 1,
    page: 1,
    totalPages: stubProduct == null ? 0 : 1,
  );

  @override
  Future<Product> updateProduct(String id, Json input) async {
    lastUpdatedProductId = id;
    lastUpdatedProductInput = input;
    return Product.fromJson({
      'id': id,
      'name': input['name'],
      'unit': input['unit'],
      'defaultPrice': input['defaultPrice'],
      'costPrice': input['costPrice'],
      'stockQuantity': input['stockQuantity'],
      'trackInventory': input['trackInventory'],
      'isActive': input['isActive'],
      'currency': 'VND',
      'updatedAt': '2026-12-20T12:00:00Z',
    });
  }

  @override
  Future<Dashboard> dashboard({
    String period = 'today',
    DateTime? from,
    DateTime? to,
  }) async => Dashboard.fromJson({
    'currency': 'VND',
    'period': period,
    'periodSales': 1000000,
    'periodCogs': 400000,
    'periodGrossProfit': 600000,
    'inventoryValuation': 2500000,
    'periodPayments': 900000,
    'periodPurchases': 500000,
    'periodSupplierPayments': 500000,
    'periodExpenses': 100000,
    'periodNetProfit': 500000,
    'outstandingCustomers': 100000,
    'outstandingSuppliers': 0,
    'unpaidCustomers': [],
    'unpaidSuppliers': [],
    'recentActivity': [],
  });

  @override
  Future<DebtAgingReport> debtAging() async => DebtAgingReport.fromJson({
    'currency': 'VND',
    'asOfDate': '2026-12-20T00:00:00Z',
    'totalReceivables': 100000,
    'totalOverdue': 0,
    'buckets': [],
    'topOverdueCustomers': [],
  });
}

void main() {
  test('Product, Customer, and Supplier parse updatedAt from JSON', () {
    const ts = '2026-12-19T10:15:30Z';
    final product = Product.fromJson({
      'id': 'p1',
      'name': 'Coffee',
      'unit': 'kg',
      'defaultPrice': 100000,
      'costPrice': 60000,
      'stockQuantity': 5,
      'currency': 'VND',
      'isActive': true,
      'trackInventory': true,
      'updatedAt': ts,
    });
    final customer = Customer.fromJson({
      'id': 'c1',
      'name': 'Minh',
      'status': 'Active',
      'currency': 'VND',
      'totalSales': 0,
      'totalPaid': 0,
      'outstandingBalance': 0,
      'salesCount': 0,
      'updatedAt': ts,
    });
    final supplier = Supplier.fromJson({
      'id': 's1',
      'name': 'Ace',
      'status': 'Active',
      'currency': 'VND',
      'totalPurchases': 0,
      'totalPaid': 0,
      'outstandingBalance': 0,
      'purchaseCount': 0,
      'updatedAt': ts,
    });

    expect(product.updatedAt, ts);
    expect(customer.updatedAt, ts);
    expect(supplier.updatedAt, ts);
  });

  testWidgets(
    'ProductsScreen edit form forwards expectedUpdatedAtUtc on update',
    (tester) async {
      final store = SessionStore();
      final repo = _FakeConcurrencyRepository(store);
      final app =
          AppController(repository: repo, sessionStore: store)
            ..initializing = false
            ..user = UserProfile.fromJson({
              'id': 'u1',
              'tenantId': 't1',
              'email': 'owner@example.test',
              'role': 'TenantAdmin',
              'preferredCurrency': 'VND',
            });

      final product = Product.fromJson({
        'id': 'prod-1',
        'name': 'Tea',
        'unit': 'box',
        'defaultPrice': 50000,
        'costPrice': 30000,
        'stockQuantity': 10,
        'currency': 'VND',
        'isActive': true,
        'trackInventory': true,
        'updatedAt': '2026-12-19T12:00:00Z',
      });
      repo.stubProduct = product;

      await tester.pumpWidget(
        AppScope(
          controller: app,
          child: const MaterialApp(home: ProductsScreen()),
        ),
      );
      await tester.pumpAndSettle();

      await tester.tap(find.text('Tea'));
      await tester.pumpAndSettle();

      final saveBtn = find.text('Save product');
      await tester.ensureVisible(saveBtn);
      await tester.tap(saveBtn);
      await tester.pumpAndSettle();

      expect(repo.lastUpdatedProductId, 'prod-1');
      expect(
        repo.lastUpdatedProductInput?['expectedUpdatedAtUtc'],
        '2026-12-19T12:00:00Z',
      );
    },
  );

  testWidgets('ReportsScreen displays Gross profit and Inventory valuation', (
    tester,
  ) async {
    final store = SessionStore();
    final repo = _FakeConcurrencyRepository(store);
    final app =
        AppController(repository: repo, sessionStore: store)
          ..initializing = false
          ..user = UserProfile.fromJson({
            'id': 'u1',
            'tenantId': 't1',
            'email': 'owner@example.test',
            'role': 'TenantAdmin',
            'preferredCurrency': 'VND',
          });

    await tester.pumpWidget(
      AppScope(
        controller: app,
        child: const MaterialApp(home: ReportsScreen()),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('Gross profit'), findsOneWidget);
    expect(find.text('Inventory valuation'), findsOneWidget);
  });
}
