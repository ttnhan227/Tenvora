import 'dart:convert';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:intl/intl.dart';

import '../../state/app_controller.dart';
import '../localization/languages.dart';

String tr(BuildContext context, String en, String vi) =>
    translate(AppScope.of(context).languageCode, en, vi);

bool isZeroDecimalCurrency(String? currency) =>
    (currency ?? '').trim().toUpperCase() == 'VND';

String money(num value, [String currency = 'VND']) {
  final code = currency.trim().isEmpty ? 'VND' : currency.trim().toUpperCase();
  if (isZeroDecimalCurrency(code)) {
    final formatted = NumberFormat('#,##0', 'vi_VN').format(value.round());
    return '$formatted ₫';
  }
  return NumberFormat.currency(
    name: code,
    symbol: '$code ',
    decimalDigits: 2,
  ).format(value);
}

String editableMoneyText(num? value, [String currency = 'VND']) {
  if (value == null) return '';
  if (isZeroDecimalCurrency(currency)) {
    return NumberFormat('#,##0', 'vi_VN').format(value.round());
  }
  return NumberFormat('0.####', 'en_US').format(value);
}

String editableNumberText(num? value) {
  if (value == null) return '';
  return NumberFormat('0.####', 'en_US').format(value);
}

String stockQuantity(num value) => NumberFormat('0.###').format(value);

String shortDate(DateTime date) =>
    DateFormat('dd MMM yyyy').format(date.toLocal());
String compactDate(DateTime date) =>
    DateFormat('dd/MM/yy').format(date.toLocal());
String shortDateTime(DateTime date) =>
    DateFormat('dd/MM/yy HH:mm').format(date.toLocal());

final _groupedDotThousands = RegExp(r'^[+-]?[1-9]\d{0,2}(\.\d{3})+$');
final _groupedCommaThousands = RegExp(r'^[+-]?[1-9]\d{0,2}(,\d{3})+$');

double numberOf(String value, {String? locale, String? currency}) {
  var normalized = value
      .replaceAll(RegExp(r'[\s\u00a0\u202f₫đ]'), '')
      .replaceAll(RegExp(r'vnd', caseSensitive: false), '');
  if (normalized.isEmpty) return 0;

  final isVnd = isZeroDecimalCurrency(currency);
  final decimal = NumberFormat.decimalPattern(locale).symbols.DECIMAL_SEP;

  if (normalized.contains(',') && normalized.contains('.')) {
    if (normalized.lastIndexOf(',') > normalized.lastIndexOf('.')) {
      normalized = normalized.replaceAll('.', '').replaceAll(',', '.');
    } else {
      normalized = normalized.replaceAll(',', '');
    }
  } else if (normalized.contains('.')) {
    final dotCount = '.'.allMatches(normalized).length;
    final treatAsThousands =
        dotCount > 1 ||
        ((isVnd ||
                (currency == null &&
                    (locale == null ||
                        !locale.toLowerCase().startsWith('en')))) &&
            _groupedDotThousands.hasMatch(normalized));
    if (treatAsThousands) {
      normalized = normalized.replaceAll('.', '');
    }
  } else if (normalized.contains(',')) {
    final commaCount = ','.allMatches(normalized).length;
    final treatAsThousands =
        commaCount > 1 ||
        ((isVnd || decimal != ',') &&
            _groupedCommaThousands.hasMatch(normalized)) ||
        decimal != ',';
    normalized = normalized.replaceAll(',', treatAsThousands ? '' : '.');
  }

  final parsed = double.tryParse(normalized);
  if (parsed == null || !parsed.isFinite) return 0;
  return isVnd ? parsed.roundToDouble() : parsed;
}

class CurrencyInputFormatter extends TextInputFormatter {
  CurrencyInputFormatter({this.currency = 'VND'});

  final String currency;

  @override
  TextEditingValue formatEditUpdate(
    TextEditingValue oldValue,
    TextEditingValue newValue,
  ) {
    if (!isZeroDecimalCurrency(currency)) {
      return newValue;
    }

    final digitsOnly = newValue.text.replaceAll(RegExp(r'[^\d]'), '');
    if (digitsOnly.isEmpty) {
      return const TextEditingValue(
        text: '',
        selection: TextSelection.collapsed(offset: 0),
      );
    }

    final parsed = int.tryParse(digitsOnly);
    if (parsed == null) return oldValue;

    final formatted = NumberFormat('#,##0', 'vi_VN').format(parsed);
    final digitsBeforeCursor =
        newValue.selection.end <= 0
            ? 0
            : newValue.text
                .substring(
                  0,
                  newValue.selection.end.clamp(0, newValue.text.length),
                )
                .replaceAll(RegExp(r'[^\d]'), '')
                .length;

    var cursor = 0;
    var seenDigits = 0;
    while (cursor < formatted.length && seenDigits < digitsBeforeCursor) {
      if (RegExp(r'\d').hasMatch(formatted[cursor])) {
        seenDigits++;
      }
      cursor++;
    }

    return TextEditingValue(
      text: formatted,
      selection: TextSelection.collapsed(offset: cursor),
    );
  }
}

const supportedCurrencies = [
  'USD',
  'EUR',
  'GBP',
  'VND',
  'BRL',
  'IDR',
  'MXN',
  'CAD',
  'AUD',
  'CHF',
  'JPY',
  'INR',
  'SGD',
  'HKD',
  'KRW',
  'CNY',
  'THB',
  'AED',
];

String imageDataUrl(List<int> bytes) {
  final mime =
      bytes.length >= 4 && bytes[0] == 137 && bytes[1] == 80
          ? 'image/png'
          : bytes.length >= 12 &&
              ascii.decode(bytes.sublist(0, 4), allowInvalid: true) == 'RIFF'
          ? 'image/webp'
          : 'image/jpeg';
  return 'data:$mime;base64,${base64Encode(bytes)}';
}

Uint8List? dataUrlBytes(String? value) {
  if (value == null || !value.contains(',')) return null;
  try {
    return base64Decode(value.substring(value.indexOf(',') + 1));
  } catch (_) {
    return null;
  }
}

String readableError(Object error) {
  final text = error.toString();
  if (text.contains('GoogleSignInException') &&
      text.contains('clientConfigurationError')) {
    return 'Google sign-in is not configured for this Android build. '
        'Install the latest Tenvora build and try again.';
  }
  if (text.startsWith('ApiFailure: ')) return text.substring(12);
  if (text.startsWith('Exception: ')) return text.substring(11);
  return text;
}
