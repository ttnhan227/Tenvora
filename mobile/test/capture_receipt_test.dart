import 'dart:convert';
import 'dart:typed_data';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:image_picker/image_picker.dart';
import 'package:tenvora_mobile/core/network/api_client.dart';
import 'package:tenvora_mobile/core/storage/session_store.dart';
import 'package:tenvora_mobile/data/tenvora_repository.dart';
import 'package:tenvora_mobile/domain/models.dart';
import 'package:tenvora_mobile/state/app_controller.dart';
import 'package:tenvora_mobile/ui/business/capture_receipt_sheet.dart';

class _FakeCaptureRepository extends TenvoraRepository {
  _FakeCaptureRepository(SessionStore store) : super(ApiClient(store));

  int analyzeCalls = 0;
  int confirmCalls = 0;
  String? lastConfirmedActionId;
  Map<String, dynamic>? lastOverrides;
  String? lastDocTypeHint;

  @override
  Future<Json> analyzeCapture({
    required String dataUrl,
    String? docTypeHint,
    String? rawText,
  }) async {
    analyzeCalls++;
    lastDocTypeHint = docTypeHint;
    return {
      'actionId': 'act-123',
      'intent': 'expense',
      'status': 'PendingConfirmation',
      'draft': {
        'documentType': 'expense',
        'vendorName': 'Highlands Supply',
        'date': '2026-12-20T00:00:00Z',
        'currency': 'VND',
        'totalAmount': 450000,
        'category': 'Utilities',
        'notes': 'Monthly electricity bill',
      },
      'duplicate': {
        'isPossibleDuplicate': true,
        'reason': 'A matching 450,000 VND receipt already exists today.',
      },
    };
  }

  @override
  Future<Json> confirmAiAction(
    String actionId, {
    Map<String, dynamic>? overrides,
    bool confirmed = true,
  }) async {
    confirmCalls++;
    lastConfirmedActionId = actionId;
    lastOverrides = overrides;
    return {'actionId': actionId, 'status': 'Executed'};
  }
}

void main() {
  final validPngBytes = base64Decode(
    'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==',
  );

  testWidgets(
    'Capture receipt flow: consent -> analyze -> review with duplicate warning -> edit -> confirm',
    (tester) async {
      final store = SessionStore();
      final repo = _FakeCaptureRepository(store);
      final app =
          AppController(repository: repo, sessionStore: store)
            ..initializing = false
            ..user = UserProfile.fromJson({
              'id': 'owner-1',
              'tenantId': 'tenant-1',
              'email': 'owner@example.test',
              'role': 'TenantAdmin',
              'preferredCurrency': 'VND',
            });

      await tester.pumpWidget(
        AppScope(
          controller: app,
          child: MaterialApp(
            home: Scaffold(
              body: CaptureReceiptSheet(
                initialDocType: 'expense',
                pickImage:
                    (_) async => XFile.fromData(
                      Uint8List.fromList(validPngBytes),
                      mimeType: 'image/png',
                      name: 'receipt.png',
                    ),
              ),
            ),
          ),
        ),
      );

      // Step 1: Tap Take photo -> shows AI consent disclosure first
      await tester.tap(find.text('Take photo'));
      await tester.pumpAndSettle();
      expect(find.text('Before using AI'), findsOneWidget);
      expect(repo.analyzeCalls, 0);

      // Agree to AI consent -> triggers analyzeCapture and transitions to Step 2 Review
      await tester.tap(find.text('Agree and continue'));
      await tester.pumpAndSettle();
      expect(repo.analyzeCalls, 1);
      expect(repo.lastDocTypeHint, 'expense');
      expect(find.text('Review receipt'), findsOneWidget);
      expect(
        find.text('A matching 450,000 VND receipt already exists today.'),
        findsOneWidget,
      );
      expect(find.text('Highlands Supply'), findsOneWidget);

      // Step 2: Edit amount and category
      final amountField = find.widgetWithText(TextFormField, 'Total amount');
      await tester.enterText(amountField, '500000');
      final categoryField = find.widgetWithText(TextFormField, 'Category');
      await tester.enterText(categoryField, 'Supplies');
      await tester.pump();

      // Step 3: Tap Confirm & Record
      final confirmButton = find.text('Confirm & Record');
      await tester.ensureVisible(confirmButton);
      await tester.tap(confirmButton);
      await tester.pumpAndSettle();

      expect(repo.confirmCalls, 1);
      expect(repo.lastConfirmedActionId, 'act-123');
      expect(repo.lastOverrides, isNotNull);
      expect(repo.lastOverrides!['amount'], 500000);
      expect(repo.lastOverrides!['category'], 'Supplies');
    },
  );
}
