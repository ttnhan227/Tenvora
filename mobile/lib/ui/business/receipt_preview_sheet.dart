import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../../core/utils/formatters.dart';
import '../../domain/models.dart';
import '../../state/app_controller.dart';
import '../widgets/common.dart';

final _safeBankBinPattern = RegExp(r'^[A-Za-z0-9]{2,16}$');
final _safeBankAccountPattern = RegExp(r'^[A-Za-z0-9]{4,34}$');

String? buildVietQrUrl({required Sale sale, required UserProfile? user}) {
  if (sale.currency.toUpperCase() != 'VND') return null;
  final bin = (user?.bankBin ?? '').trim().toUpperCase();
  final account = (user?.bankAccountNumber ?? '').replaceAll(
    RegExp(r'\s+'),
    '',
  );
  if (!_safeBankBinPattern.hasMatch(bin) ||
      !_safeBankAccountPattern.hasMatch(account)) {
    return null;
  }
  final amount =
      (sale.outstandingBalance > 0 ? sale.outstandingBalance : sale.totalAmount)
          .round();
  final accountName = (user?.bankAccountName ?? '').trim();
  final query = <String, String>{
    'amount': '$amount',
    'addInfo': sale.saleNumber,
    if (accountName.isNotEmpty) 'accountName': accountName,
  };
  return Uri.https(
    'img.vietqr.io',
    '/image/$bin-$account-compact2.png',
    query,
  ).toString();
}

String buildReceiptShareText({
  required Sale sale,
  required UserProfile? user,
  required bool isVietnamese,
}) {
  final shopName =
      (user?.companyName.trim().isNotEmpty ?? false)
          ? user!.companyName.trim()
          : 'Tenvora';
  final footer = (user?.receiptFooter ?? '').trim();
  final statusLabel =
      sale.status == 'Voided'
          ? (isVietnamese ? 'Đã hủy' : 'Voided')
          : switch (sale.paymentStatus) {
            'Paid' => isVietnamese ? 'Đã thanh toán' : 'Paid',
            'Partially paid' =>
              isVietnamese ? 'Trả một phần' : 'Partially paid',
            'Unpaid' => isVietnamese ? 'Chưa thanh toán' : 'Unpaid',
            _ => sale.paymentStatus,
          };

  final lines = <String>[
    '=== ${shopName.toUpperCase()} ===',
    isVietnamese ? 'PHIẾU BÁN HÀNG' : 'SALES RECEIPT',
    '${isVietnamese ? 'Mã đơn' : 'Invoice'}: ${sale.saleNumber}',
    '${isVietnamese ? 'Ngày' : 'Date'}: ${shortDate(sale.soldAt)}',
    '${isVietnamese ? 'Khách hàng' : 'Customer'}: ${sale.customerName}',
    '${isVietnamese ? 'Trạng thái' : 'Status'}: $statusLabel',
    '--------------------------------',
    for (final item in sale.items)
      '${item.productName} (${stockQuantity(item.quantity)} ${item.unit} × ${money(item.unitPrice, sale.currency)}) = ${money(item.lineTotal, sale.currency)}',
    '--------------------------------',
    '${isVietnamese ? 'Tổng tiền' : 'Total'}: ${money(sale.totalAmount, sale.currency)}',
    '${isVietnamese ? 'Đã trả' : 'Paid'}: ${money(sale.paidAmount, sale.currency)}',
    '${isVietnamese ? 'Còn nợ' : 'Balance Due'}: ${money(sale.outstandingBalance, sale.currency)}',
    if (sale.notes?.trim().isNotEmpty ?? false)
      '${isVietnamese ? 'Ghi chú' : 'Notes'}: ${sale.notes!.trim()}',
    '--------------------------------',
    footer.isNotEmpty
        ? footer
        : (isVietnamese ? 'Cảm ơn quý khách!' : 'Thank you for your business!'),
  ];
  return lines.join('\n');
}

String buildDebtReminderShareText({
  required Customer customer,
  required List<Sale> sales,
  required UserProfile? user,
  required bool isVietnamese,
}) {
  final shopName =
      (user?.companyName.trim().isNotEmpty ?? false)
          ? user!.companyName.trim()
          : 'Tenvora';
  final today = compactDate(DateTime.now());
  final unpaidSales =
      sales
          .where((s) => s.status == 'Posted' && s.outstandingBalance > 0)
          .toList();
  final balanceText = money(customer.outstandingBalance, customer.currency);

  if (isVietnamese) {
    final buffer =
        StringBuffer()
          ..writeln('Kính gửi Quý khách ${customer.name},')
          ..writeln(
            '$shopName xin gửi thông báo đối soát công nợ tính đến ngày $today:',
          )
          ..writeln()
          ..writeln('- Tổng dư nợ hiện tại: $balanceText');
    if (unpaidSales.isNotEmpty) {
      buffer.writeln('- Chi tiết các đơn chưa thanh toán:');
      for (final sale in unpaidSales) {
        buffer.writeln(
          '  • Đơn ${sale.saleNumber} (${compactDate(sale.soldAt)}): còn nợ ${money(sale.outstandingBalance, sale.currency)}',
        );
      }
    }
    buffer
      ..writeln()
      ..writeln(
        'Quý khách vui lòng kiểm tra và thanh toán qua chuyển khoản hoặc tại cửa hàng giúp shop nhé.',
      )
      ..write('Xin chân thành cảm ơn Quý khách!');
    return buffer.toString();
  }

  final buffer =
      StringBuffer()
        ..writeln('Dear ${customer.name},')
        ..writeln(
          '$shopName is sharing an account balance update as of $today:',
        )
        ..writeln()
        ..writeln('- Current Outstanding Balance: $balanceText');
  if (unpaidSales.isNotEmpty) {
    buffer.writeln('- Unpaid Invoices:');
    for (final sale in unpaidSales) {
      buffer.writeln(
        '  • Invoice ${sale.saleNumber} (${compactDate(sale.soldAt)}): ${money(sale.outstandingBalance, sale.currency)}',
      );
    }
  }
  buffer
    ..writeln()
    ..writeln('Please review and arrange payment at your earliest convenience.')
    ..write('Thank you for your business!');
  return buffer.toString();
}

String buildStatementShareText({
  required Customer customer,
  required Json statement,
  required UserProfile? user,
  required bool isVietnamese,
  DateTime? from,
  DateTime? to,
}) {
  final shopName =
      (user?.companyName.trim().isNotEmpty ?? false)
          ? user!.companyName.trim()
          : 'Tenvora';
  final currency = customer.currency;
  final totalDebits = money(jsonDouble(statement['totalDebits']), currency);
  final totalCredits = money(jsonDouble(statement['totalCredits']), currency);
  final closingBalance = money(
    jsonDouble(statement['closingBalance']),
    currency,
  );
  final rangeText =
      from != null || to != null
          ? '${from != null ? compactDate(from) : '...'} - ${to != null ? compactDate(to) : '...'}'
          : (isVietnamese ? 'Tất cả thời gian' : 'All time');

  final lines = <String>[
    '=== ${shopName.toUpperCase()} ===',
    isVietnamese ? 'SAO KÊ CÔNG NỢ KHÁCH HÀNG' : 'CUSTOMER ACCOUNT STATEMENT',
    '${isVietnamese ? 'Khách hàng' : 'Customer'}: ${customer.name}',
    '${isVietnamese ? 'Kỳ đối soát' : 'Period'}: $rangeText',
    '--------------------------------',
    '${isVietnamese ? 'Tổng mua (Phát sinh nợ)' : 'Total Debits'}: $totalDebits',
    '${isVietnamese ? 'Đã thanh toán' : 'Total Credits'}: $totalCredits',
    '${isVietnamese ? 'Số dư nợ hiện tại' : 'Closing Balance'}: $closingBalance',
  ];
  return lines.join('\n');
}

Future<void> showReceiptPreviewSheet(
  BuildContext context, {
  required Sale sale,
}) => showModalBottomSheet<void>(
  context: context,
  isScrollControlled: true,
  useSafeArea: true,
  builder: (_) => ReceiptPreviewSheet(sale: sale),
);

class ReceiptPreviewSheet extends StatelessWidget {
  const ReceiptPreviewSheet({super.key, required this.sale});

  final Sale sale;

  @override
  Widget build(BuildContext context) {
    final app = AppScope.of(context);
    final user = app.user;
    final isVi = app.languageCode == 'vi';
    final shopName =
        (user?.companyName.trim().isNotEmpty ?? false)
            ? user!.companyName.trim()
            : 'Tenvora';
    final footer = (user?.receiptFooter ?? '').trim();
    final vietQrUrl = buildVietQrUrl(sale: sale, user: user);

    return SafeArea(
      child: SingleChildScrollView(
        padding: const EdgeInsets.fromLTRB(20, 16, 20, 24),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Row(
              children: [
                const Icon(Icons.receipt_long_outlined),
                const SizedBox(width: 8),
                Expanded(
                  child: Text(
                    tr(context, 'Sales receipt', 'Phiếu bán hàng'),
                    style: Theme.of(context).textTheme.titleLarge,
                  ),
                ),
                IconButton(
                  tooltip: tr(context, 'Close', 'Đóng'),
                  onPressed: () => Navigator.pop(context),
                  icon: const Icon(Icons.close),
                ),
              ],
            ),
            const SizedBox(height: 12),
            PaperCard(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  Text(
                    shopName,
                    textAlign: TextAlign.center,
                    style: Theme.of(context).textTheme.titleLarge?.copyWith(
                      fontWeight: FontWeight.w800,
                    ),
                  ),
                  const SizedBox(height: 4),
                  Text(
                    tr(context, 'SALES RECEIPT', 'PHIẾU BÁN HÀNG'),
                    textAlign: TextAlign.center,
                    style: Theme.of(context).textTheme.labelMedium,
                  ),
                  const SizedBox(height: 12),
                  _ReceiptMetaRow(
                    label: tr(context, 'Invoice', 'Mã đơn'),
                    value: sale.saleNumber,
                  ),
                  _ReceiptMetaRow(
                    label: tr(context, 'Date', 'Ngày'),
                    value: shortDate(sale.soldAt),
                  ),
                  _ReceiptMetaRow(
                    label: tr(context, 'Customer', 'Khách hàng'),
                    value: sale.customerName,
                  ),
                  const Divider(height: 20),
                  for (final item in sale.items)
                    Padding(
                      padding: const EdgeInsets.symmetric(vertical: 4),
                      child: Row(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Expanded(
                            child: Column(
                              crossAxisAlignment: CrossAxisAlignment.start,
                              children: [
                                Text(
                                  item.productName,
                                  style: const TextStyle(
                                    fontWeight: FontWeight.w700,
                                  ),
                                ),
                                Text(
                                  '${stockQuantity(item.quantity)} ${item.unit} × ${money(item.unitPrice, sale.currency)}',
                                  style: Theme.of(context).textTheme.bodySmall,
                                ),
                              ],
                            ),
                          ),
                          const SizedBox(width: 8),
                          Text(
                            money(item.lineTotal, sale.currency),
                            style: const TextStyle(fontWeight: FontWeight.w700),
                          ),
                        ],
                      ),
                    ),
                  const Divider(height: 20),
                  _ReceiptMetaRow(
                    label: tr(context, 'Total', 'Tổng cộng'),
                    value: money(sale.totalAmount, sale.currency),
                    emphasize: true,
                  ),
                  _ReceiptMetaRow(
                    label: tr(context, 'Paid', 'Đã thanh toán'),
                    value: money(sale.paidAmount, sale.currency),
                  ),
                  _ReceiptMetaRow(
                    label: tr(context, 'Balance due', 'Còn nợ'),
                    value: money(sale.outstandingBalance, sale.currency),
                    emphasize: sale.outstandingBalance > 0,
                  ),
                  if (vietQrUrl != null) ...[
                    const Divider(height: 24),
                    Text(
                      tr(
                        context,
                        'Scan VietQR to Pay',
                        'Quét mã VietQR chuyển khoản',
                      ),
                      textAlign: TextAlign.center,
                      style: Theme.of(context).textTheme.labelLarge,
                    ),
                    const SizedBox(height: 10),
                    Center(
                      child: ClipRRect(
                        borderRadius: BorderRadius.circular(12),
                        child: Image.network(
                          vietQrUrl,
                          width: 196,
                          height: 196,
                          fit: BoxFit.contain,
                          semanticLabel: tr(
                            context,
                            'VietQR payment code',
                            'Mã thanh toán VietQR',
                          ),
                          errorBuilder:
                              (_, _, _) => Padding(
                                padding: const EdgeInsets.all(12),
                                child: Text(
                                  '${user?.bankBin ?? ''} · ${user?.bankAccountNumber ?? ''}',
                                  textAlign: TextAlign.center,
                                  style: Theme.of(context).textTheme.bodySmall,
                                ),
                              ),
                        ),
                      ),
                    ),
                  ] else if (sale.currency.toUpperCase() == 'VND') ...[
                    const Divider(height: 24),
                    Text(
                      tr(
                        context,
                        'Add your bank account in Settings to show a VietQR payment code on receipts.',
                        'Thêm tài khoản ngân hàng trong Cài đặt để hiện mã VietQR trên phiếu bán hàng.',
                      ),
                      textAlign: TextAlign.center,
                      style: Theme.of(context).textTheme.bodySmall,
                    ),
                  ],
                  const Divider(height: 20),
                  Text(
                    footer.isNotEmpty
                        ? footer
                        : tr(
                          context,
                          'Thank you for your business!',
                          'Cảm ơn quý khách!',
                        ),
                    textAlign: TextAlign.center,
                    style: Theme.of(context).textTheme.bodySmall,
                  ),
                ],
              ),
            ),
            const SizedBox(height: 14),
            FilledButton.icon(
              onPressed: () async {
                final text = buildReceiptShareText(
                  sale: sale,
                  user: user,
                  isVietnamese: isVi,
                );
                await Clipboard.setData(ClipboardData(text: text));
                if (!context.mounted) return;
                Navigator.pop(context);
                showMessage(
                  context,
                  tr(
                    context,
                    'Receipt copied for Zalo / SMS',
                    'Đã sao chép phiếu bán hàng để gửi Zalo',
                  ),
                );
              },
              icon: const Icon(Icons.copy_outlined),
              label: Text(
                tr(context, 'Copy receipt for Zalo', 'Sao chép phiếu gửi Zalo'),
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _ReceiptMetaRow extends StatelessWidget {
  const _ReceiptMetaRow({
    required this.label,
    required this.value,
    this.emphasize = false,
  });

  final String label;
  final String value;
  final bool emphasize;

  @override
  Widget build(BuildContext context) {
    final valueStyle =
        emphasize
            ? Theme.of(
              context,
            ).textTheme.titleMedium?.copyWith(fontWeight: FontWeight.w800)
            : Theme.of(
              context,
            ).textTheme.bodyMedium?.copyWith(fontWeight: FontWeight.w600);
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 2),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Expanded(
            child: Text(label, style: Theme.of(context).textTheme.bodySmall),
          ),
          const SizedBox(width: 8),
          Flexible(
            child: Text(value, textAlign: TextAlign.end, style: valueStyle),
          ),
        ],
      ),
    );
  }
}
