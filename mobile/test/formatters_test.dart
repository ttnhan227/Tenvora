import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:intl/date_symbol_data_local.dart';
import 'package:tenvora_mobile/core/utils/formatters.dart';

void main() {
  setUpAll(() async {
    await initializeDateFormatting('vi_VN');
    await initializeDateFormatting('en_US');
  });

  group('numberOf VND and multi-currency parsing', () {
    test('parses Vietnamese thousands-dotted VND without 1000x loss', () {
      expect(numberOf('150.000'), 150000);
      expect(numberOf('150.000', currency: 'VND'), 150000);
      expect(numberOf('150.000', locale: 'vi'), 150000);
      expect(numberOf('1.250.000'), 1250000);
      expect(numberOf('1.250.000', currency: 'VND'), 1250000);
      expect(numberOf('150,000'), 150000);
      expect(numberOf('150,000', currency: 'VND'), 150000);
      expect(numberOf('150000'), 150000);
      expect(numberOf('150.000 ₫', currency: 'VND'), 150000);
      expect(numberOf('150000.0', currency: 'VND'), 150000);
    });

    test('preserves decimal parsing for non-VND currencies and quantities', () {
      expect(numberOf('12.50'), 12.5);
      expect(numberOf('12.50', currency: 'USD'), 12.5);
      expect(numberOf('1,250.50', currency: 'USD'), 1250.5);
      expect(numberOf('1,250.50', locale: 'en'), 1250.5);
      expect(numberOf('1.250,50', currency: 'EUR', locale: 'vi'), 1250.5);
      expect(numberOf('2.5'), 2.5);
      expect(numberOf('0.250'), 0.25);
      expect(numberOf('-5.5'), -5.5);
    });
  });

  group('money and editableMoneyText formatting', () {
    test(
      'formats VND with 0 decimals and trailing symbol regardless of locale',
      () {
        expect(money(150000, 'VND'), '150.000 ₫');
        expect(money(1250000, 'vnd'), '1.250.000 ₫');
        expect(money(150000.4, 'VND'), '150.000 ₫');
        expect(editableMoneyText(150000.0, 'VND'), '150.000');
        expect(editableMoneyText(0.0, 'VND'), '0');
      },
    );

    test(
      'preserves 2 decimals for USD and strips redundant .0 in editable text',
      () {
        expect(money(12.5, 'USD'), contains('12.50'));
        expect(money(1250.75, 'USD'), contains('1,250.75'));
        expect(editableMoneyText(12.5, 'USD'), '12.5');
        expect(editableMoneyText(12.55, 'USD'), '12.55');
        expect(editableMoneyText(100.0, 'USD'), '100');
      },
    );
  });

  group('CurrencyInputFormatter', () {
    test('formats live VND input with dot separators', () {
      final formatter = CurrencyInputFormatter(currency: 'VND');
      final result = formatter.formatEditUpdate(
        const TextEditingValue(text: '15000'),
        const TextEditingValue(
          text: '150000',
          selection: TextSelection.collapsed(offset: 6),
        ),
      );
      expect(result.text, '150.000');
      expect(result.selection.baseOffset, 7);
    });

    test('passes through decimal USD input untouched', () {
      final formatter = CurrencyInputFormatter(currency: 'USD');
      const incoming = TextEditingValue(
        text: '12.50',
        selection: TextSelection.collapsed(offset: 5),
      );
      final result = formatter.formatEditUpdate(
        const TextEditingValue(text: '12.5'),
        incoming,
      );
      expect(result.text, '12.50');
    });
  });
}
