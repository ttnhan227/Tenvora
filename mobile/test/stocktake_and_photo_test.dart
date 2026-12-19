import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tenvora_mobile/core/network/api_client.dart';
import 'package:tenvora_mobile/core/storage/session_store.dart';
import 'package:tenvora_mobile/core/theme/tenvora_theme.dart';
import 'package:tenvora_mobile/data/tenvora_repository.dart';
import 'package:tenvora_mobile/domain/models.dart';
import 'package:tenvora_mobile/state/app_controller.dart';
import 'package:tenvora_mobile/ui/business/products_screen.dart';

class _StocktakeRepository extends TenvoraRepository {
  _StocktakeRepository(SessionStore store) : super(ApiClient(store));

  String? lastStockFilter;
  Json? lastAdjustment;

  final _product = Product.fromJson({
    'id': 'prod-1',
    'name': 'Tôm sú tươi',
    'sku': 'TOM-01',
    'unit': 'kg',
    'defaultPrice': 300000,
    'costPrice': 220000,
    'stockQuantity': 20,
    'minStockLevel': 5,
    'currency': 'VND',
    'isActive': true,
    'trackInventory': true,
  });

  @override
  Future<PagedResult<Product>> products({
    String search = '',
    int page = 1,
    bool? active = true,
    String? stock,
    String? category,
  }) async {
    lastStockFilter = stock;
    return PagedResult(
      items: [_product],
      totalCount: 1,
      page: 1,
      totalPages: 1,
    );
  }

  @override
  Future<Json> adjustStock(Json input) async {
    lastAdjustment = input;
    return {
      'id': 'adj-1',
      'productId': _product.id,
      'quantityBefore': 20,
      'adjustmentQuantity': -2,
      'quantityAfter': 18,
      'reason': input['reason'],
    };
  }
}

void main() {
  testWidgets(
    'ProductsScreen filters low stock and submits physical-count targetQuantity',
    (tester) async {
      final store = SessionStore();
      final repo = _StocktakeRepository(store);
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
            home: const ProductsScreen(),
          ),
        ),
      );
      await tester.pumpAndSettle();

      // Tap Low stock filter chip
      await tester.tap(find.text('Sắp hết'));
      await tester.pumpAndSettle();
      expect(repo.lastStockFilter, 'low_stock');

      // Tap Stock check directly on the product card
      await tester.tap(find.text('Kiểm kho'));
      await tester.pumpAndSettle();

      expect(find.text('Tồn thực tế'), findsOneWidget);
      await tester.enterText(
        find.widgetWithText(TextField, 'Tồn thực tế'),
        '18',
      );
      await tester.tap(find.text('Hư hỏng / Hao hụt'));
      await tester.pumpAndSettle();

      await tester.tap(find.text('Lưu kiểm kho'));
      await tester.pumpAndSettle();

      expect(repo.lastAdjustment, isNotNull);
      expect(repo.lastAdjustment!['targetQuantity'], 18.0);
      expect(repo.lastAdjustment!['adjustmentQuantity'], 0);
      expect(repo.lastAdjustment!['reason'], 'spoilage');
    },
  );

  testWidgets(
    'buildProductPhoto resolves server /media/ URL into Image.network',
    (tester) async {
      final store = SessionStore();
      final repo = _StocktakeRepository(store);
      final controller =
          AppController(repository: repo, sessionStore: store)
            ..initializing = false
            ..languageCode = 'vi';
      addTearDown(controller.dispose);

      await tester.pumpWidget(
        AppScope(
          controller: controller,
          child: MaterialApp(
            home: Scaffold(
              body: Builder(
                builder:
                    (context) => buildProductPhoto(
                      context,
                      '/media/products/shrimp.jpg',
                      height: 120,
                    ),
              ),
            ),
          ),
        ),
      );

      final image = tester.widget<Image>(find.byType(Image));
      expect(image.image, isA<NetworkImage>());
      final network = image.image as NetworkImage;
      expect(network.url, contains('/media/products/shrimp.jpg'));
    },
  );
}
