import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tenvora_mobile/core/network/api_client.dart';
import 'package:tenvora_mobile/core/storage/session_store.dart';
import 'package:tenvora_mobile/core/theme/tenvora_theme.dart';
import 'package:tenvora_mobile/data/tenvora_repository.dart';
import 'package:tenvora_mobile/domain/models.dart';
import 'package:tenvora_mobile/state/app_controller.dart';
import 'package:tenvora_mobile/ui/business/products_screen.dart';
import 'package:tenvora_mobile/ui/management/management_screens.dart';

class _CategoriesAndReportsRepository extends TenvoraRepository {
  _CategoriesAndReportsRepository(SessionStore store) : super(ApiClient(store));

  String? lastCategoryFilter;
  String? lastDashboardPeriod;
  DateTime? lastDashboardFrom;
  DateTime? lastDashboardTo;

  final _products = [
    Product.fromJson({
      'id': 'prod-1',
      'name': 'Trà xanh 0 độ',
      'sku': 'TX-01',
      'category': 'Đồ uống',
      'unit': 'chai',
      'defaultPrice': 10000,
      'costPrice': 7000,
      'stockQuantity': 40,
      'minStockLevel': 10,
      'currency': 'VND',
      'isActive': true,
      'trackInventory': true,
    }),
  ];

  @override
  Future<List<String>> productCategories() async => [
    'Đồ uống',
    'Thực phẩm khô',
  ];

  @override
  Future<PagedResult<Product>> products({
    String search = '',
    int page = 1,
    bool? active = true,
    String? stock,
    String? category,
  }) async {
    lastCategoryFilter = category;
    return PagedResult(
      items: _products,
      totalCount: _products.length,
      page: 1,
      totalPages: 1,
    );
  }

  @override
  Future<Dashboard> dashboard({
    String period = 'today',
    DateTime? from,
    DateTime? to,
  }) async {
    lastDashboardPeriod = period;
    lastDashboardFrom = from;
    lastDashboardTo = to;
    return Dashboard.fromJson({
      'currency': 'VND',
      'period': period,
      'periodSales': 4500000,
      'periodCogs': 2500000,
      'periodExpenses': 500000,
      'periodPurchases': 1000000,
      'periodNetProfit': 1500000,
      'outstandingCustomers': 500000,
      'outstandingSuppliers': 200000,
      'unpaidCustomers': [],
      'unpaidSuppliers': [],
      'recentActivity': [],
    });
  }

  @override
  Future<DebtAgingReport> debtAging() async => DebtAgingReport.fromJson({
    'currency': 'VND',
    'totalReceivables': 500000,
    'totalOverdue': 0,
    'buckets': [],
    'topOverdueCustomers': [],
  });
}

AppController _buildController(
  _CategoriesAndReportsRepository repo,
  SessionStore store,
) =>
    AppController(repository: repo, sessionStore: store)
      ..initializing = false
      ..languageCode = 'vi'
      ..user = UserProfile.fromJson({
        'id': 'u-1',
        'tenantId': 't-1',
        'email': 'owner@tenvora.test',
        'role': 'TenantAdmin',
        'companyName': 'Tạp Hóa Cô Ba',
        'preferredCurrency': 'VND',
      });

void main() {
  testWidgets(
    'ProductsScreen renders category chips and filters products by selected category',
    (tester) async {
      final store = SessionStore();
      final repo = _CategoriesAndReportsRepository(store);
      final app = _buildController(repo, store);
      addTearDown(app.dispose);

      await tester.pumpWidget(
        AppScope(
          controller: app,
          child: MaterialApp(
            theme: tenvoraTheme(Brightness.light),
            home: const ProductsScreen(),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.text('Tất cả danh mục'), findsOneWidget);
      expect(find.widgetWithText(FilterChip, 'Đồ uống'), findsOneWidget);
      expect(find.textContaining('Đồ uống · TX-01'), findsOneWidget);

      await tester.tap(find.widgetWithText(FilterChip, 'Đồ uống'));
      await tester.pumpAndSettle();

      expect(repo.lastCategoryFilter, 'Đồ uống');
    },
  );

  testWidgets(
    'ReportsScreen switches to custom date range and copies report summary and CSV to clipboard',
    (tester) async {
      final copied = <String>[];
      TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
          .setMockMethodCallHandler(SystemChannels.platform, (call) async {
            if (call.method == 'Clipboard.setData') {
              final args = call.arguments as Map<dynamic, dynamic>;
              copied.add('${args['text'] ?? ''}');
            }
            return null;
          });
      addTearDown(() {
        TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
            .setMockMethodCallHandler(SystemChannels.platform, null);
      });

      final store = SessionStore();
      final repo = _CategoriesAndReportsRepository(store);
      final app = _buildController(repo, store);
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

      // Switch to custom date range preset
      final customChip = find.widgetWithText(ChoiceChip, 'Tùy chọn ngày');
      await tester.ensureVisible(customChip);
      await tester.tap(customChip);
      await tester.pumpAndSettle();

      expect(repo.lastDashboardPeriod, 'custom');
      expect(repo.lastDashboardFrom, isNotNull);
      expect(repo.lastDashboardTo, isNotNull);
      expect(find.textContaining('Từ ngày:'), findsOneWidget);
      expect(find.textContaining('Đến ngày:'), findsOneWidget);

      // Copy Zalo/SMS summary
      await tester.tap(find.text('Sao chép báo cáo'));
      await tester.pumpAndSettle();
      expect(copied, hasLength(1));
      expect(copied.first, contains('Tạp Hóa Cô Ba'));
      expect(copied.first, contains('Doanh thu'));

      // Copy CSV export
      await tester.tap(find.text('Sao chép CSV'));
      await tester.pumpAndSettle();
      expect(copied, hasLength(2));
      expect(copied.last, contains('Metric,Period,Currency,Amount'));
      expect(copied.last, contains('Revenue'));
    },
  );
}
