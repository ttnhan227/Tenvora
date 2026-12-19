import 'dart:io';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:shared_preferences/shared_preferences.dart';
import 'package:tenvora_mobile/core/network/api_client.dart';
import 'package:tenvora_mobile/core/storage/session_store.dart';
import 'package:tenvora_mobile/core/theme/tenvora_theme.dart';
import 'package:tenvora_mobile/data/tenvora_repository.dart';
import 'package:tenvora_mobile/domain/models.dart';
import 'package:tenvora_mobile/state/app_controller.dart';
import 'package:tenvora_mobile/ui/business/customers_screen.dart';
import 'package:tenvora_mobile/ui/business/products_screen.dart';
import 'package:tenvora_mobile/ui/dashboard/dashboard_screen.dart';

class _MemorySessionStore extends SessionStore {
  @override
  Future<void> clear() async {
    accessToken = null;
    refreshToken = null;
  }
}

class _FlakyApiClient extends ApiClient {
  _FlakyApiClient(super.store);

  bool offline = false;

  @override
  Future<Json> get(String path, {Map<String, dynamic>? query}) async {
    if (offline) {
      throw const SocketException('No internet connection');
    }
    if (path == '/business-dashboard') {
      return {
        'currency': 'VND',
        'period': query?['period'] ?? 'today',
        'todaySales': 1250000,
        'todayPayments': 1000000,
        'todayPurchases': 0,
        'todaySupplierPayments': 0,
        'todayExpenses': 100000,
        'periodSales': 1250000,
        'periodCogs': 700000,
        'periodPayments': 1000000,
        'periodPurchases': 0,
        'periodSupplierPayments': 0,
        'periodExpenses': 100000,
        'periodNetProfit': 450000,
        'outstandingCustomers': 250000,
        'outstandingSuppliers': 0,
        'unpaidCustomers': [],
        'unpaidSuppliers': [],
        'recentActivity': [],
      };
    }
    if (path == '/products') {
      return {
        'items': [
          {
            'id': 'prod-1',
            'name': 'Cà phê Robusta',
            'sku': 'CF-01',
            'unit': 'kg',
            'defaultPrice': 220000,
            'costPrice': 150000,
            'stockQuantity': 15,
            'minStockLevel': 5,
            'currency': 'VND',
            'isActive': true,
            'trackInventory': true,
          },
        ],
        'totalCount': 1,
        'page': 1,
        'totalPages': 1,
      };
    }
    if (path == '/products/categories') {
      return {'value': []};
    }
    if (path == '/customers') {
      return {
        'items': [
          {
            'id': 'cust-1',
            'name': 'Chị Lan',
            'phone': '0901234567',
            'status': 'Active',
            'currency': 'VND',
            'totalSales': 500000,
            'totalPaid': 250000,
            'outstandingBalance': 250000,
            'salesCount': 2,
          },
        ],
        'totalCount': 1,
        'page': 1,
        'totalPages': 1,
        'totalOutstanding': 250000,
      };
    }
    if (path == '/dashboard/attention' || path == '/dashboard/insight') {
      return {'value': []};
    }
    return {};
  }

  @override
  Future<dynamic> post(
    String path, {
    Object? data,
    Map<String, dynamic>? headers,
  }) async => {};
}

AppController _buildApp(TenvoraRepository repo, SessionStore store) {
  repo.setCacheTenant('tenant-a');
  return AppController(repository: repo, sessionStore: store)
    ..initializing = false
    ..languageCode = 'vi'
    ..user = UserProfile.fromJson({
      'id': 'u-1',
      'tenantId': 'tenant-a',
      'email': 'owner@tenvora.test',
      'role': 'TenantAdmin',
      'companyName': 'Tạp Hóa Cô Ba',
      'preferredCurrency': 'VND',
    });
}

void main() {
  setUp(() {
    SharedPreferences.setMockInitialValues({});
  });

  testWidgets(
    'Dashboard, Products, and Customers fall back to tenant-scoped cache with offline banner when offline',
    (tester) async {
      final store = _MemorySessionStore();
      final api = _FlakyApiClient(store);
      final repo = TenvoraRepository(api);
      final app = _buildApp(repo, store);
      addTearDown(app.dispose);

      // 1. Prime caches while online
      await repo.dashboard(period: 'today');
      await repo.products();
      await repo.customers();
      expect(repo.isOfflineCache.value, isFalse);

      // 2. Drop network connectivity
      api.offline = true;

      // Dashboard renders cached data + offline banner
      await tester.pumpWidget(
        AppScope(
          controller: app,
          child: MaterialApp(
            theme: tenvoraTheme(Brightness.light),
            home: const Scaffold(body: DashboardScreen()),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(repo.isOfflineCache.value, isTrue);
      expect(
        find.text('Đang ngoại tuyến — hiển thị dữ liệu gần nhất'),
        findsOneWidget,
      );
      expect(find.text('Thử lại'), findsOneWidget);

      // Products renders cached product + offline banner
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

      expect(find.text('Cà phê Robusta'), findsOneWidget);
      expect(
        find.text('Đang ngoại tuyến — hiển thị dữ liệu gần nhất'),
        findsOneWidget,
      );

      // Customers renders cached customer + offline banner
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

      expect(find.text('Chị Lan'), findsOneWidget);
      expect(
        find.text('Đang ngoại tuyến — hiển thị dữ liệu gần nhất'),
        findsOneWidget,
      );

      // 3. Logout clears tenant-scoped read cache so another user cannot read it
      await app.logout();
      expect(repo.isOfflineCache.value, isFalse);
      await expectLater(() => repo.products(), throwsA(isA<SocketException>()));
    },
  );
}
