import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tenvora_mobile/core/network/api_client.dart';
import 'package:tenvora_mobile/core/storage/session_store.dart';
import 'package:tenvora_mobile/core/theme/tenvora_theme.dart';
import 'package:tenvora_mobile/data/tenvora_repository.dart';
import 'package:tenvora_mobile/domain/models.dart';
import 'package:tenvora_mobile/state/app_controller.dart';
import 'package:tenvora_mobile/ui/business/customers_screen.dart';
import 'package:tenvora_mobile/ui/business/receipt_preview_sheet.dart';

class _StatementRepository extends TenvoraRepository {
  _StatementRepository(SessionStore store) : super(ApiClient(store));

  @override
  Future<Json> customerStatement(
    String id, {
    DateTime? from,
    DateTime? to,
  }) async => {
    'openingBalance': 0,
    'totalDebits': 2500000,
    'totalCredits': 1000000,
    'closingBalance': 1500000,
    'entries': [
      {
        'date': '2026-12-01T08:00:00Z',
        'type': 'Sale',
        'reference': 'SALE-20261201-0001',
        'description': 'Tôm sú 5 kg',
        'debit': 2500000,
        'credit': 0,
        'runningBalance': 2500000,
      },
      {
        'date': '2026-12-05T10:00:00Z',
        'type': 'Payment',
        'reference': 'PAY-001',
        'description': 'Tiền mặt',
        'debit': 0,
        'credit': 1000000,
        'runningBalance': 1500000,
      },
    ],
  };
}

Sale _sampleSale() => Sale.fromJson({
  'id': 'sale-100',
  'saleNumber': 'SALE-20261208-0001',
  'customerId': 'cust-1',
  'customerName': 'Chị Lan',
  'currency': 'VND',
  'totalAmount': 600000,
  'paidAmount': 200000,
  'outstandingBalance': 400000,
  'paymentStatus': 'Partially paid',
  'status': 'Posted',
  'soldAt': '2026-12-08T09:30:00Z',
  'items': [
    {
      'id': 'item-1',
      'productId': 'prod-1',
      'productName': 'Tôm sú tươi',
      'unit': 'kg',
      'quantity': 2,
      'unitPrice': 300000,
      'lineTotal': 600000,
    },
  ],
  'payments': [],
});

void main() {
  testWidgets(
    'ReceiptPreviewSheet renders real shop name, VietQR when configured, and Settings hint when unconfigured',
    (tester) async {
      final store = SessionStore();
      final repo = _StatementRepository(store);
      final configuredUser = UserProfile.fromJson({
        'id': 'u-1',
        'tenantId': 't-1',
        'email': 'coba@tenvora.test',
        'role': 'TenantAdmin',
        'companyName': 'Tiệm Hải Sản Cô Ba',
        'preferredCurrency': 'VND',
        'bankBin': '970415',
        'bankAccountNumber': '113366668888',
        'bankAccountName': 'NGUYEN THI BA',
        'receiptFooter': 'Cảm ơn quý khách đã ủng hộ Cô Ba!',
      });
      final unconfiguredUser = UserProfile.fromJson({
        'id': 'u-2',
        'tenantId': 't-1',
        'email': 'coba@tenvora.test',
        'role': 'TenantAdmin',
        'companyName': 'Tiệm Hải Sản Cô Ba',
        'preferredCurrency': 'VND',
      });
      final sale = _sampleSale();

      final qrUrl = buildVietQrUrl(sale: sale, user: configuredUser);
      expect(qrUrl, isNotNull);
      expect(qrUrl, contains('970415-113366668888-compact2.png'));
      expect(qrUrl, contains('amount=400000'));
      expect(buildVietQrUrl(sale: sale, user: unconfiguredUser), isNull);

      final shareText = buildReceiptShareText(
        sale: sale,
        user: configuredUser,
        isVietnamese: true,
      );
      expect(shareText, contains('TIỆM HẢI SẢN CÔ BA'));
      expect(shareText, contains('SALE-20261208-0001'));
      expect(shareText, contains('Cảm ơn quý khách đã ủng hộ Cô Ba!'));

      final app =
          AppController(repository: repo, sessionStore: store)
            ..initializing = false
            ..languageCode = 'vi'
            ..user = unconfiguredUser;
      addTearDown(app.dispose);

      await tester.pumpWidget(
        AppScope(
          controller: app,
          child: MaterialApp(
            theme: tenvoraTheme(Brightness.light),
            home: Scaffold(body: ReceiptPreviewSheet(sale: sale)),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.text('Tiệm Hải Sản Cô Ba'), findsOneWidget);
      expect(find.text('SALE-20261208-0001'), findsOneWidget);
      expect(find.text('Tôm sú tươi'), findsOneWidget);
      expect(
        find.text(
          'Thêm tài khoản ngân hàng trong Cài đặt để hiện mã VietQR trên phiếu bán hàng.',
        ),
        findsOneWidget,
      );
      expect(find.text('Sao chép phiếu gửi Zalo'), findsOneWidget);
    },
  );

  testWidgets(
    'CustomerStatementScreen renders without overflow at 320px width and 1.5x text scale with Thu nợ and Copy buttons',
    (tester) async {
      final store = SessionStore();
      final repo = _StatementRepository(store);
      final app =
          AppController(repository: repo, sessionStore: store)
            ..initializing = false
            ..languageCode = 'vi'
            ..user = UserProfile.fromJson({
              'id': 'u-1',
              'tenantId': 't-1',
              'email': 'coba@tenvora.test',
              'role': 'TenantAdmin',
              'companyName': 'Tiệm Hải Sản Cô Ba',
              'preferredCurrency': 'VND',
            });
      addTearDown(app.dispose);

      final customer = Customer.fromJson({
        'id': 'cust-1',
        'name': 'Chị Lan',
        'phone': '0912345678',
        'currency': 'VND',
        'totalSales': 2500000,
        'totalPaid': 1000000,
        'outstandingBalance': 1500000,
        'salesCount': 1,
      });

      await tester.binding.setSurfaceSize(const Size(320, 640));
      addTearDown(() => tester.binding.setSurfaceSize(null));

      await tester.pumpWidget(
        AppScope(
          controller: app,
          child: MaterialApp(
            theme: tenvoraTheme(Brightness.light),
            builder:
                (context, child) => MediaQuery(
                  data: MediaQuery.of(
                    context,
                  ).copyWith(textScaler: const TextScaler.linear(1.5)),
                  child: child!,
                ),
            home: CustomerStatementScreen(customer: customer),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(tester.takeException(), isNull);
      expect(find.text('Chị Lan'), findsOneWidget);
      await tester.scrollUntilVisible(
        find.text('Thu nợ'),
        150,
        scrollable: find.byType(Scrollable).first,
      );
      expect(find.text('Thu nợ'), findsOneWidget);
      expect(find.text('Sao chép sao kê'), findsOneWidget);
    },
  );
}
