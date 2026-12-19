import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tenvora_mobile/core/network/api_client.dart';
import 'package:tenvora_mobile/core/storage/session_store.dart';
import 'package:tenvora_mobile/core/theme/tenvora_theme.dart';
import 'package:tenvora_mobile/data/tenvora_repository.dart';
import 'package:tenvora_mobile/domain/models.dart';
import 'package:tenvora_mobile/state/app_controller.dart';
import 'package:tenvora_mobile/ui/business/sales_screen.dart';
import 'package:tenvora_mobile/ui/management/management_screens.dart';

class _ReturnsAndAgingRepository extends TenvoraRepository {
  _ReturnsAndAgingRepository(SessionStore store) : super(ApiClient(store));

  Json? lastReturnPayload;

  @override
  Future<Sale> sale(String id) async => Sale.fromJson({
    'id': id,
    'saleNumber': 'SAL-20261216-0001',
    'customerId': 'cust-1',
    'customerName': 'Chị Lan',
    'currency': 'VND',
    'discountAmount': 20000,
    'returnedAmount': 0,
    'totalAmount': 540000,
    'paidAmount': 200000,
    'outstandingBalance': 340000,
    'paymentStatus': 'Partially paid',
    'status': 'Posted',
    'soldAt': '2026-12-16T08:00:00Z',
    'items': [
      {
        'id': 'item-1',
        'productId': 'prod-1',
        'productName': 'Mực ống tươi',
        'unit': 'kg',
        'quantity': 2,
        'unitPrice': 280000,
        'lineTotal': 560000,
      },
    ],
    'payments': [],
    'returns': [],
  });

  @override
  Future<SaleReturn> createSaleReturn(String saleId, Json input) async {
    lastReturnPayload = input;
    return SaleReturn.fromJson({
      'id': 'ret-1',
      'saleId': saleId,
      'customerId': 'cust-1',
      'returnNumber': 'RET-001',
      'returnDate': '2026-12-16T09:00:00Z',
      'totalReturnAmount': 280000,
      'restockInventory': input['restockInventory'] ?? true,
      'reason': input['reason'],
      'items': [],
    });
  }

  @override
  Future<Dashboard> dashboard([String period = 'month']) async =>
      Dashboard.fromJson({
        'currency': 'VND',
        'periodSales': 1000000,
        'periodCogs': 400000,
        'periodExpenses': 100000,
        'periodPurchases': 500000,
        'periodNetProfit': 500000,
        'outstandingCustomers': 600000,
        'outstandingSuppliers': 0,
        'unpaidCustomers': [],
        'lowStockProducts': [],
        'recentActivity': [],
      });

  @override
  Future<DebtAgingReport> debtAging() async => DebtAgingReport.fromJson({
    'currency': 'VND',
    'totalOutstanding': 600000,
    'totalOverdue': 400000,
    'buckets': [
      {'key': 'current', 'label': 'Current', 'amount': 200000, 'saleCount': 1},
      {'key': '1_30', 'label': '1-30 days', 'amount': 150000, 'saleCount': 1},
      {'key': '31_60', 'label': '31-60 days', 'amount': 250000, 'saleCount': 1},
      {'key': '61_90', 'label': '61-90 days', 'amount': 0, 'saleCount': 0},
      {'key': 'over_90', 'label': 'Over 90 days', 'amount': 0, 'saleCount': 0},
    ],
    'customers': [],
  });
}

void main() {
  testWidgets(
    'SaleDetailScreen shows Discount and opens partial Return sheet with pre-checked restock toggle',
    (tester) async {
      final store = SessionStore();
      final repo = _ReturnsAndAgingRepository(store);
      final app =
          AppController(repository: repo, sessionStore: store)
            ..initializing = false
            ..languageCode = 'vi'
            ..user = UserProfile.fromJson({
              'id': 'u-1',
              'tenantId': 't-1',
              'email': 'owner@tenvora.test',
              'role': 'TenantAdmin',
              'companyName': 'Hải Sản Cô Ba',
              'preferredCurrency': 'VND',
            });
      addTearDown(app.dispose);

      await tester.pumpWidget(
        AppScope(
          controller: app,
          child: MaterialApp(
            theme: tenvoraTheme(Brightness.light),
            home: const SaleDetailScreen(saleId: 'sale-1'),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.text('Giảm giá'), findsOneWidget);
      final returnBtn = find.text('Trả hàng');
      await tester.scrollUntilVisible(returnBtn, 200);
      expect(returnBtn, findsOneWidget);

      await tester.tap(returnBtn);
      await tester.pumpAndSettle();

      expect(find.text('Cộng lại vào tồn kho'), findsOneWidget);
      final checkbox = tester.widget<CheckboxListTile>(
        find.byType(CheckboxListTile),
      );
      expect(checkbox.value, isTrue);
    },
  );

  testWidgets('ReportsScreen renders Debt Aging 30/60/90-day buckets', (
    tester,
  ) async {
    final store = SessionStore();
    final repo = _ReturnsAndAgingRepository(store);
    final app =
        AppController(repository: repo, sessionStore: store)
          ..initializing = false
          ..languageCode = 'vi'
          ..user = UserProfile.fromJson({
            'id': 'u-1',
            'tenantId': 't-1',
            'email': 'owner@tenvora.test',
            'role': 'TenantAdmin',
            'companyName': 'Hải Sản Cô Ba',
            'preferredCurrency': 'VND',
          });
    addTearDown(app.dispose);

    await tester.pumpWidget(
      AppScope(
        controller: app,
        child: MaterialApp(
          theme: tenvoraTheme(Brightness.light),
          home: const ReportsScreen(),
        ),
      ),
    );
    await tester.pumpAndSettle();

    final agingHeader = find.text('Tuổi nợ khách hàng');
    await tester.scrollUntilVisible(
      agingHeader,
      200,
      scrollable: find.byType(Scrollable).first,
    );
    await tester.drag(find.byType(Scrollable).first, const Offset(0, -250));
    await tester.pumpAndSettle();
    expect(agingHeader, findsOneWidget);
    expect(find.text('Tổng nợ quá hạn'), findsOneWidget);
    expect(find.text('Chưa quá hạn'), findsOneWidget);
    expect(find.text('1-30 ngày'), findsOneWidget);
    expect(find.text('31-60 ngày'), findsOneWidget);
    expect(find.text('61-90 ngày'), findsOneWidget);
    expect(find.text('Trên 90 ngày'), findsOneWidget);
  });
}
