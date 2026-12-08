import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tenvora_mobile/core/network/api_client.dart';
import 'package:tenvora_mobile/core/storage/session_store.dart';
import 'package:tenvora_mobile/core/theme/tenvora_theme.dart';
import 'package:tenvora_mobile/data/tenvora_repository.dart';
import 'package:tenvora_mobile/domain/models.dart';
import 'package:tenvora_mobile/state/app_controller.dart';
import 'package:tenvora_mobile/ui/auth/auth_screen.dart';
import 'package:tenvora_mobile/ui/auth/onboarding_screen.dart';

class _OnboardingCaptureRepository extends TenvoraRepository {
  _OnboardingCaptureRepository(SessionStore store) : super(ApiClient(store));

  Map<String, dynamic>? submittedPayload;

  @override
  Future<UserProfile> completeOnboarding(Map<String, dynamic> input) async {
    submittedPayload = input;
    return UserProfile.fromJson({
      'id': 'owner-vn',
      'tenantId': 'tenant-vn',
      'email': 'coba@example.com',
      'role': 'TenantAdmin',
      'companyName': input['companyName'],
      'preferredCurrency': input['preferredCurrency'],
      'businessType': input['businessType'],
      'onboardingCompleted': true,
    });
  }
}

void main() {
  testWidgets(
    'AuthScreen defaults register currency to VND in Vietnamese and shows forgot password guidance',
    (tester) async {
      final store = SessionStore();
      final app =
          AppController(
              repository: _OnboardingCaptureRepository(store),
              sessionStore: store,
            )
            ..initializing = false
            ..languageCode = 'vi';
      addTearDown(app.dispose);

      await tester.pumpWidget(
        AppScope(
          controller: app,
          child: MaterialApp(
            theme: tenvoraTheme(Brightness.light),
            home: const AuthScreen(),
          ),
        ),
      );

      expect(find.text('Quên mật khẩu?'), findsOneWidget);
      await tester.tap(find.text('Quên mật khẩu?'));
      await tester.pumpAndSettle();
      expect(find.text('Khôi phục quyền truy cập'), findsOneWidget);
      await tester.tap(find.text('Đóng'));
      await tester.pumpAndSettle();

      final createAccountBtn = find.text('Mới dùng Tenvora? Tạo tài khoản');
      await tester.ensureVisible(createAccountBtn);
      await tester.tap(createAccountBtn);
      await tester.pumpAndSettle();

      expect(find.text('VND'), findsOneWidget);
    },
  );

  testWidgets(
    'OnboardingScreen preserves prefilled Vietnamese shop name and VND without re-asking',
    (tester) async {
      final store = SessionStore();
      final repo = _OnboardingCaptureRepository(store);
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
              'onboardingCompleted': false,
            });
      addTearDown(app.dispose);

      await tester.pumpWidget(
        AppScope(
          controller: app,
          child: MaterialApp(
            theme: tenvoraTheme(Brightness.light),
            home: const OnboardingScreen(),
          ),
        ),
      );

      expect(find.text('Đã lấy từ bước đăng ký'), findsOneWidget);
      expect(find.text('Hải Sản Cô Ba · VND'), findsOneWidget);

      final submitBtn = find.text('Mở không gian làm việc');
      await tester.ensureVisible(submitBtn);
      await tester.tap(submitBtn);
      await tester.pumpAndSettle();

      expect(repo.submittedPayload?['companyName'], 'Hải Sản Cô Ba');
      expect(repo.submittedPayload?['preferredCurrency'], 'VND');
    },
  );
}
