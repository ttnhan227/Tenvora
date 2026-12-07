import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tenvora_mobile/core/network/api_client.dart';
import 'package:tenvora_mobile/core/storage/session_store.dart';
import 'package:tenvora_mobile/core/theme/tenvora_theme.dart';
import 'package:tenvora_mobile/data/tenvora_repository.dart';
import 'package:tenvora_mobile/domain/models.dart';
import 'package:tenvora_mobile/state/app_controller.dart';
import 'package:tenvora_mobile/ui/business/customers_screen.dart';

class _DebtHubRepository extends TenvoraRepository {
  _DebtHubRepository(SessionStore store) : super(ApiClient(store));

  bool? lastHasBalance;
  String? lastSort;

  final _debtor = Customer.fromJson({
    'id': 'cust-debt-1',
    'name': 'Chị Lan',
    'phone': '0912345678',
    'currency': 'VND',
    'totalSales': 1200000,
    'totalPaid': 300000,
    'outstandingBalance': 900000,
    'salesCount': 2,
  });

  final _settled = Customer.fromJson({
    'id': 'cust-paid-1',
    'name': 'Anh Minh',
    'phone': '0987654321',
    'currency': 'VND',
    'totalSales': 500000,
    'totalPaid': 500000,
    'outstandingBalance': 0,
    'salesCount': 1,
  });

  @override
  Future<PagedResult<Customer>> customers({
    String search = '',
    int page = 1,
    String? status = 'Active',
    bool? hasBalance,
    String? sort,
  }) async {
    lastHasBalance = hasBalance;
    lastSort = sort;
    final items = hasBalance == true ? [_debtor] : [_debtor, _settled];
    return PagedResult(
      items: items,
      totalCount: items.length,
      page: 1,
      totalPages: 1,
      totalOutstanding: 1850000,
    );
  }

  @override
  Future<Json> customerDetail(String id) async => {
    'customer': {
      'id': _debtor.id,
      'name': _debtor.name,
      'phone': _debtor.phone,
      'currency': 'VND',
      'totalSales': 1200000,
      'totalPaid': 300000,
      'outstandingBalance': 900000,
      'salesCount': 2,
    },
    'sales': [
      {
        'id': 'sale-1',
        'saleNumber': 'SALE-20261207-0001',
        'customerId': _debtor.id,
        'customerName': _debtor.name,
        'currency': 'VND',
        'totalAmount': 900000,
        'paidAmount': 0,
        'outstandingBalance': 900000,
        'paymentStatus': 'Unpaid',
        'status': 'Posted',
        'soldAt': '2026-12-07T08:00:00Z',
      },
    ],
    'payments': [],
  };
}

void main() {
  testWidgets(
    'CustomersScreen Đang nợ filter queries hasBalance=true, shows server total, and opens CustomerDetailScreen on tap',
    (tester) async {
      final store = SessionStore();
      final repo = _DebtHubRepository(store);
      final app =
          AppController(repository: repo, sessionStore: store)
            ..initializing = false
            ..languageCode = 'vi'
            ..user = UserProfile.fromJson({
              'id': 'owner-vn',
              'tenantId': 'tenant-vn',
              'email': 'coba@example.com',
              'role': 'TenantAdmin',
              'companyName': 'Hải Sản Cô Ba',
              'preferredCurrency': 'VND',
              'onboardingCompleted': true,
            });
      addTearDown(app.dispose);

      await tester.pumpWidget(
        AppScope(
          controller: app,
          child: MaterialApp(
            theme: tenvoraTheme(Brightness.light),
            home: const CustomersScreen(),
          ),
        ),
      );
      await tester.pumpAndSettle();

      // Server-returned totalOutstanding banner renders across pages
      expect(find.text('Tổng khách đang nợ'), findsOneWidget);
      expect(find.text('1.850.000 ₫'), findsOneWidget);

      // Tap Đang nợ filter chip
      await tester.tap(find.text('Đang nợ'));
      await tester.pumpAndSettle();
      expect(repo.lastHasBalance, true);
      expect(repo.lastSort, 'balance_desc');
      expect(find.text('Chị Lan'), findsOneWidget);
      expect(find.text('Anh Minh'), findsNothing);

      // Tapping customer opens CustomerDetailScreen hub (not Edit sheet)
      await tester.tap(find.text('Chị Lan'));
      await tester.pumpAndSettle();

      expect(find.byType(CustomerDetailScreen), findsOneWidget);
      expect(find.text('Thu nợ'), findsOneWidget);
      expect(find.text('Bán hàng'), findsOneWidget);
      expect(find.text('Nhắc nợ / Gọi'), findsOneWidget);
      expect(find.text('SALE-20261207-0001'), findsOneWidget);
      expect(find.byTooltip('Sửa khách hàng'), findsOneWidget);
    },
  );
}
