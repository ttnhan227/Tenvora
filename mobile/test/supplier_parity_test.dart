import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tenvora_mobile/core/network/api_client.dart';
import 'package:tenvora_mobile/core/storage/session_store.dart';
import 'package:tenvora_mobile/core/theme/tenvora_theme.dart';
import 'package:tenvora_mobile/data/tenvora_repository.dart';
import 'package:tenvora_mobile/domain/models.dart';
import 'package:tenvora_mobile/state/app_controller.dart';
import 'package:tenvora_mobile/ui/business/purchases_screen.dart';
import 'package:tenvora_mobile/ui/business/suppliers_screen.dart';

class _SupplierParityRepository extends TenvoraRepository {
  _SupplierParityRepository(SessionStore store) : super(ApiClient(store));

  @override
  Future<Json> supplierDetail(String id) async => {
    'supplier': {
      'id': id,
      'name': 'Kho Hải Sản Miền Tây',
      'phone': '0901234567',
      'status': 'Active',
      'currency': 'VND',
      'totalPurchases': 2500000,
      'totalPaid': 1000000,
      'outstandingBalance': 1500000,
      'purchaseCount': 1,
    },
    'purchases': [
      {
        'id': 'pur-1',
        'purchaseNumber': 'PUR-20261205-0001',
        'supplierId': id,
        'supplierName': 'Kho Hải Sản Miền Tây',
        'currency': 'VND',
        'totalAmount': 2500000,
        'paidAmount': 1000000,
        'outstandingBalance': 1500000,
        'paymentStatus': 'Partially paid',
        'status': 'Posted',
        'purchasedAt': '2026-12-05T08:00:00Z',
        'items': [
          {
            'id': 'item-1',
            'description': 'Tôm sú tươi',
            'unit': 'kg',
            'quantity': 10,
            'unitCost': 250000,
            'lineTotal': 2500000,
          },
        ],
        'payments': [],
      },
    ],
  };

  @override
  Future<Purchase> purchase(String id) async => Purchase.fromJson({
    'id': id,
    'purchaseNumber': 'PUR-20261205-0001',
    'supplierId': 'sup-1',
    'supplierName': 'Kho Hải Sản Miền Tây',
    'currency': 'VND',
    'totalAmount': 2500000,
    'paidAmount': 1000000,
    'outstandingBalance': 1500000,
    'paymentStatus': 'Partially paid',
    'status': 'Posted',
    'purchasedAt': '2026-12-05T08:00:00Z',
    'items': [
      {
        'id': 'item-1',
        'description': 'Tôm sú tươi',
        'unit': 'kg',
        'quantity': 10,
        'unitCost': 250000,
        'lineTotal': 2500000,
      },
    ],
    'payments': [],
  });
}

void main() {
  testWidgets(
    'SupplierDetailScreen displays payable balance and Trả nợ NCC / Nhập hàng / Sao kê NCC actions',
    (tester) async {
      final store = SessionStore();
      final repo = _SupplierParityRepository(store);
      final app =
          AppController(repository: repo, sessionStore: store)
            ..initializing = false
            ..languageCode = 'vi'
            ..user = UserProfile.fromJson({
              'id': 'u-1',
              'tenantId': 't-1',
              'email': 'owner@tenvora.test',
              'role': 'TenantAdmin',
              'companyName': 'Tiệm Hải Sản Cô Ba',
              'preferredCurrency': 'VND',
            });
      addTearDown(app.dispose);

      await tester.pumpWidget(
        AppScope(
          controller: app,
          child: MaterialApp(
            theme: tenvoraTheme(Brightness.light),
            home: const SupplierDetailScreen(supplierId: 'sup-1'),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.text('Kho Hải Sản Miền Tây'), findsOneWidget);
      expect(find.text('Trả nợ NCC'), findsOneWidget);
      expect(find.text('Nhập hàng'), findsOneWidget);
      expect(find.text('Sao kê NCC'), findsOneWidget);
      expect(find.text('PUR-20261205-0001'), findsOneWidget);
    },
  );

  testWidgets(
    'PurchaseDetailScreen displays Paid and We owe payable summary card',
    (tester) async {
      final store = SessionStore();
      final repo = _SupplierParityRepository(store);
      final app =
          AppController(repository: repo, sessionStore: store)
            ..initializing = false
            ..languageCode = 'vi'
            ..user = UserProfile.fromJson({
              'id': 'u-1',
              'tenantId': 't-1',
              'email': 'owner@tenvora.test',
              'role': 'TenantAdmin',
              'companyName': 'Tiệm Hải Sản Cô Ba',
              'preferredCurrency': 'VND',
            });
      addTearDown(app.dispose);

      await tester.pumpWidget(
        AppScope(
          controller: app,
          child: MaterialApp(
            theme: tenvoraTheme(Brightness.light),
            home: const PurchaseDetailScreen(purchaseId: 'pur-1'),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.text('PUR-20261205-0001'), findsOneWidget);
      expect(find.text('Đã thanh toán'), findsOneWidget);
      expect(find.text('Còn nợ NCC'), findsOneWidget);
    },
  );
}
