import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tenvora_mobile/core/network/api_client.dart';
import 'package:tenvora_mobile/core/storage/session_store.dart';
import 'package:tenvora_mobile/core/theme/tenvora_theme.dart';
import 'package:tenvora_mobile/data/tenvora_repository.dart';
import 'package:tenvora_mobile/domain/models.dart';
import 'package:tenvora_mobile/state/app_controller.dart';
import 'package:tenvora_mobile/ui/business/sales_screen.dart';

class _SaleFormCaptureRepository extends TenvoraRepository {
  _SaleFormCaptureRepository(SessionStore store) : super(ApiClient(store));

  Map<String, dynamic>? lastSalePayload;

  @override
  Future<List<Customer>> allCustomers() async => [
    Customer.fromJson({
      'id': 'cust-1',
      'name': 'Chị Lan',
      'currency': 'VND',
      'outstandingBalance': 150000,
    }),
  ];

  @override
  Future<List<Product>> allProducts() async => [
    Product.fromJson({
      'id': 'prod-1',
      'name': 'Mực ống tươi',
      'unit': 'kg',
      'defaultPrice': 280000,
      'stockQuantity': 15,
      'trackInventory': true,
      'currency': 'VND',
    }),
  ];

  @override
  Future<Sale> createSale(Map<String, dynamic> input) async {
    lastSalePayload = input;
    return Sale.fromJson({
      'id': 'sale-1',
      'saleNumber': 'SALE-20261207-0001',
      'customerId': input['customerId'] ?? 'walkin-1',
      'customerName': input['isWalkIn'] == true ? 'Khách lẻ' : 'Chị Lan',
      'currency': 'VND',
      'totalAmount': 540000,
      'paidAmount': input['paymentAmount'] ?? 0,
      'outstandingBalance': 0,
      'paymentStatus': 'Paid',
      'status': 'Posted',
      'soldAt': '2026-12-07T08:00:00Z',
    });
  }
}

void main() {
  testWidgets(
    'SaleFormScreen supports walk-in cash-only guard, duplicate merge, editable unit price, and paid-in-full default',
    (tester) async {
      final store = SessionStore();
      final repo = _SaleFormCaptureRepository(store);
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
            home: const SaleFormScreen(),
          ),
        ),
      );
      await tester.pumpAndSettle();

      // Switch to 1-tap Walk-in guest
      await tester.tap(find.text('Khách lẻ'));
      await tester.pumpAndSettle();
      expect(find.text('Đơn khách lẻ cần thanh toán đủ.'), findsOneWidget);

      // Add Mực ống tươi twice -> should auto-merge to qty 2 instead of duplicate line
      for (var i = 0; i < 2; i++) {
        final addBtn = find.text('Thêm');
        await tester.ensureVisible(addBtn);
        await tester.tap(addBtn);
        await tester.pumpAndSettle();
        await tester.tap(find.text('Mực ống tươi').last);
        await tester.pumpAndSettle();
      }
      expect(find.text('2'), findsOneWidget);

      // Edit unit price from 280.000 to 270.000
      await tester.tap(find.text('Sửa giá / SL'));
      await tester.pumpAndSettle();
      await tester.enterText(
        find.widgetWithText(TextField, 'Đơn giá'),
        '270000',
      );
      await tester.tap(find.text('Lưu'));
      await tester.pumpAndSettle();

      // Paid in full is default -> posts full 540000 with isWalkIn = true
      await tester.scrollUntilVisible(
        find.text('Ghi nhận bán hàng'),
        300,
        scrollable: find.byType(Scrollable).first,
      );
      await tester.pumpAndSettle();
      await tester.tap(find.text('Ghi nhận bán hàng'));
      await tester.pumpAndSettle();

      expect(repo.lastSalePayload?['isWalkIn'], true);
      expect(repo.lastSalePayload?['paymentAmount'], 540000);
      final items = repo.lastSalePayload?['items'] as List;
      expect(items.length, 1);
      expect(items.first['quantity'], 2);
      expect(items.first['unitPrice'], 270000);
    },
  );
}
