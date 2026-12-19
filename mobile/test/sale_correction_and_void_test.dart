import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tenvora_mobile/core/network/api_client.dart';
import 'package:tenvora_mobile/core/storage/session_store.dart';
import 'package:tenvora_mobile/core/theme/tenvora_theme.dart';
import 'package:tenvora_mobile/data/tenvora_repository.dart';
import 'package:tenvora_mobile/domain/models.dart';
import 'package:tenvora_mobile/state/app_controller.dart';
import 'package:tenvora_mobile/ui/business/sales_screen.dart';

class _CorrectionRepository extends TenvoraRepository {
  _CorrectionRepository(SessionStore store) : super(ApiClient(store));

  String? correctedSaleId;
  Json? correctedPayload;
  String? voidedSaleId;
  bool? voidReversePayments;
  String? voidReason;

  final _customer = Customer.fromJson({
    'id': 'cust-1',
    'name': 'Chị Lan',
    'currency': 'VND',
    'status': 'Active',
  });

  final _product = Product.fromJson({
    'id': 'prod-1',
    'name': 'Tôm sú',
    'unit': 'kg',
    'defaultPrice': 300000,
    'costPrice': 200000,
    'stockQuantity': 10,
    'currency': 'VND',
    'isActive': true,
    'trackInventory': true,
  });

  late final _sale = Sale.fromJson({
    'id': 'sale-1',
    'saleNumber': 'SALE-20260401-0001',
    'customerId': 'cust-1',
    'customerName': 'Chị Lan',
    'currency': 'VND',
    'totalAmount': 600000,
    'paidAmount': 600000,
    'outstandingBalance': 0,
    'paymentStatus': 'Paid',
    'status': 'Posted',
    'notes': 'Ghi nhầm 2kg',
    'soldAt': '2026-04-01T09:00:00Z',
    'items': [
      {
        'id': 'item-1',
        'productId': 'prod-1',
        'productName': 'Tôm sú',
        'unit': 'kg',
        'quantity': 2,
        'unitPrice': 300000,
        'lineTotal': 600000,
      },
    ],
    'payments': [
      {
        'id': 'pay-1',
        'saleId': 'sale-1',
        'amount': 600000,
        'currency': 'VND',
        'method': 'Cash',
        'paidAt': '2026-04-01T09:00:00Z',
        'isReversed': false,
      },
    ],
  });

  @override
  Future<Sale> sale(String id) async => _sale;

  @override
  Future<List<Customer>> allCustomers() async => [_customer];

  @override
  Future<List<Product>> allProducts() async => [_product];

  @override
  Future<Sale> correctSale(String id, Json input) async {
    correctedSaleId = id;
    correctedPayload = input;
    return _sale;
  }

  @override
  Future<Sale> voidSale(
    String id, {
    required bool reversePayments,
    String? reason,
  }) async {
    voidedSaleId = id;
    voidReversePayments = reversePayments;
    voidReason = reason;
    return _sale;
  }
}

void main() {
  testWidgets(
    'SaleDetailScreen Sửa đơn prefills SaleFormScreen and submits to correctSale',
    (tester) async {
      final store = SessionStore();
      final repo = _CorrectionRepository(store);
      final controller =
          AppController(repository: repo, sessionStore: store)
            ..initializing = false
            ..languageCode = 'vi'
            ..user = UserProfile.fromJson({
              'id': 'u-1',
              'tenantId': 'tenant-vn',
              'email': 'owner@tenvora.test',
              'fullName': 'Chủ cửa hàng',
              'companyName': 'Vựa Hải Sản',
              'role': 'TenantAdmin',
              'preferredCurrency': 'VND',
              'onboardingCompleted': true,
            });
      addTearDown(controller.dispose);

      await tester.pumpWidget(
        AppScope(
          controller: controller,
          child: MaterialApp(
            theme: tenvoraTheme(Brightness.light),
            home: const SaleDetailScreen(saleId: 'sale-1'),
          ),
        ),
      );
      await tester.pumpAndSettle();

      await tester.scrollUntilVisible(
        find.text('Sửa đơn'),
        200,
        scrollable: find.byType(Scrollable).first,
      );
      await tester.drag(find.byType(Scrollable).first, const Offset(0, -150));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Sửa đơn'));
      await tester.pumpAndSettle();

      expect(find.textContaining('SALE-20260401-0001'), findsOneWidget);
      expect(find.text('Tôm sú'), findsOneWidget);

      await tester.scrollUntilVisible(
        find.text('Ghi nhận bán hàng'),
        300,
        scrollable: find.byType(Scrollable).first,
      );
      await tester.ensureVisible(find.text('Ghi nhận bán hàng'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Ghi nhận bán hàng'));
      await tester.pumpAndSettle();

      expect(repo.correctedSaleId, 'sale-1');
      expect(repo.correctedPayload, isNotNull);
    },
  );

  testWidgets(
    'SaleDetailScreen unified Void dialog captures custom reason and reversePayments toggle',
    (tester) async {
      final store = SessionStore();
      final repo = _CorrectionRepository(store);
      final controller =
          AppController(repository: repo, sessionStore: store)
            ..initializing = false
            ..languageCode = 'vi'
            ..user = UserProfile.fromJson({
              'id': 'u-1',
              'tenantId': 'tenant-vn',
              'email': 'owner@tenvora.test',
              'fullName': 'Chủ cửa hàng',
              'companyName': 'Vựa Hải Sản',
              'role': 'TenantAdmin',
              'preferredCurrency': 'VND',
              'onboardingCompleted': true,
            });
      addTearDown(controller.dispose);

      await tester.pumpWidget(
        AppScope(
          controller: controller,
          child: MaterialApp(
            theme: tenvoraTheme(Brightness.light),
            home: const SaleDetailScreen(saleId: 'sale-1'),
          ),
        ),
      );
      await tester.pumpAndSettle();

      await tester.scrollUntilVisible(
        find.text('Hủy giao dịch'),
        200,
        scrollable: find.byType(Scrollable).first,
      );
      await tester.tap(find.text('Hủy giao dịch'));
      await tester.pumpAndSettle();

      await tester.enterText(
        find.widgetWithText(TextField, 'Lý do (không bắt buộc)'),
        'Khách đổi ý',
      );
      await tester.tap(find.text('Xác nhận hủy'));
      await tester.pumpAndSettle();

      expect(repo.voidedSaleId, 'sale-1');
      expect(repo.voidReversePayments, true);
      expect(repo.voidReason, 'Khách đổi ý');
    },
  );
}
