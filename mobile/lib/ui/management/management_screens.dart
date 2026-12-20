import 'dart:convert';

import 'package:csv/csv.dart';
import 'package:file_picker/file_picker.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../../core/localization/languages.dart';
import '../../core/theme/tenvora_theme.dart';
import '../../core/utils/formatters.dart';
import '../../data/tenvora_repository.dart';
import '../../domain/models.dart';
import '../../state/app_controller.dart';
import '../widgets/common.dart';
import '../widgets/action_guard.dart';
import '../widgets/language_picker.dart';
import '../more/privacy_screen.dart';

class ReportsScreen extends StatefulWidget {
  const ReportsScreen({super.key});
  @override
  State<ReportsScreen> createState() => _ReportsScreenState();
}

class _ReportsScreenState extends State<ReportsScreen> {
  late Future<(Dashboard, DebtAgingReport?)> _future;
  TenvoraRepository? _observedRepository;
  bool _initialized = false;
  String _period = 'month';
  DateTime _fromDate = DateTime(DateTime.now().year, DateTime.now().month, 1);
  DateTime _toDate = DateTime.now();

  void _recordsChanged() {
    if (mounted) _reload();
  }

  Future<(Dashboard, DebtAgingReport?)> _load(TenvoraRepository repo) async {
    final dash =
        _period == 'custom'
            ? await repo.dashboard(
              period: 'custom',
              from: DateTime.utc(
                _fromDate.year,
                _fromDate.month,
                _fromDate.day,
              ),
              to: DateTime.utc(_toDate.year, _toDate.month, _toDate.day),
            )
            : await repo.dashboard(period: _period);
    DebtAgingReport? aging;
    try {
      aging = await repo.debtAging();
    } catch (_) {
      aging = null;
    }
    return (dash, aging);
  }

  String _formatShortDate(DateTime date) {
    final d = date.day.toString().padLeft(2, '0');
    final m = date.month.toString().padLeft(2, '0');
    return '$d/$m/${date.year}';
  }

  String _periodLabel(BuildContext context) => switch (_period) {
    'today' => tr(context, 'Today', 'Hôm nay'),
    'week' => tr(context, 'This week', 'Tuần này'),
    'month' => tr(context, 'This month', 'Tháng này'),
    'year' => tr(context, 'This year', 'Năm nay'),
    'all' => tr(context, 'All time', 'Tất cả'),
    'custom' => '${_formatShortDate(_fromDate)} - ${_formatShortDate(_toDate)}',
    _ => _period,
  };

  Future<void> _pickDate({required bool isFrom}) async {
    final initial = isFrom ? _fromDate : _toDate;
    final picked = await showDatePicker(
      context: context,
      initialDate: initial,
      firstDate: DateTime(2020, 1, 1),
      lastDate: DateTime.now().add(const Duration(days: 365)),
    );
    if (picked == null || !mounted) return;
    setState(() {
      _period = 'custom';
      if (isFrom) {
        _fromDate = picked;
        if (_fromDate.isAfter(_toDate)) {
          _toDate = picked;
        }
      } else {
        _toDate = picked;
        if (_toDate.isBefore(_fromDate)) {
          _fromDate = picked;
        }
      }
      _future = _load(AppScope.of(context).repository);
    });
  }

  Future<void> _copySummary(BuildContext context, Dashboard d) async {
    final company =
        AppScope.of(context).user?.companyName ??
        tr(context, 'Tenvora Store', 'Cửa hàng Tenvora');
    final periodText = _periodLabel(context);
    final grossProfit = d.periodGrossProfit;
    final lines = [
      '$company — ${tr(context, 'Business report', 'Báo cáo kinh doanh')} ($periodText)',
      '${tr(context, 'Revenue', 'Doanh thu')}: ${money(d.periodSales, d.currency)}',
      '${tr(context, 'Cost of goods', 'Giá vốn')}: ${money(d.periodCogs, d.currency)}',
      '${tr(context, 'Gross profit', 'Lợi nhuận gộp')}: ${money(grossProfit, d.currency)}',
      '${tr(context, 'Inventory valuation', 'Giá trị tồn kho')}: ${money(d.inventoryValuation, d.currency)}',
      '${tr(context, 'Operating expense', 'Chi phí hoạt động')}: ${money(d.periodExpenses, d.currency)}',
      '${tr(context, 'Net profit', 'Lợi nhuận ròng')}: ${money(d.periodNetProfit, d.currency)}',
      '${tr(context, 'Customer receivables', 'Phải thu khách hàng')}: ${money(d.outstandingCustomers, d.currency)}',
      '${tr(context, 'Supplier payables', 'Phải trả nhà cung cấp')}: ${money(d.outstandingSuppliers, d.currency)}',
    ];
    await Clipboard.setData(ClipboardData(text: lines.join('\n')));
    if (context.mounted) {
      showMessage(
        context,
        tr(context, 'Report summary copied', 'Đã sao chép tóm tắt báo cáo'),
      );
    }
  }

  String _csvCell(Object value) {
    final text = '$value';
    if (text.contains(',') || text.contains('"') || text.contains('\n')) {
      return '"${text.replaceAll('"', '""')}"';
    }
    return text;
  }

  Future<void> _copyCsv(BuildContext context, Dashboard d) async {
    final periodText = _periodLabel(context);
    final grossProfit = d.periodGrossProfit;
    final rows = [
      ['Metric', 'Period', 'Currency', 'Amount'],
      ['Revenue', periodText, d.currency, d.periodSales],
      ['Cost of goods', periodText, d.currency, d.periodCogs],
      ['Gross profit', periodText, d.currency, grossProfit],
      ['Inventory valuation', periodText, d.currency, d.inventoryValuation],
      ['Operating expense', periodText, d.currency, d.periodExpenses],
      ['Net profit', periodText, d.currency, d.periodNetProfit],
      ['Customer receivables', periodText, d.currency, d.outstandingCustomers],
      ['Supplier payables', periodText, d.currency, d.outstandingSuppliers],
    ];
    final csvText = rows.map((row) => row.map(_csvCell).join(',')).join('\n');
    await Clipboard.setData(ClipboardData(text: csvText));
    if (context.mounted) {
      showMessage(
        context,
        tr(context, 'CSV report copied', 'Đã sao chép báo cáo CSV'),
      );
    }
  }

  @override
  void dispose() {
    _observedRepository?.changes.removeListener(_recordsChanged);
    super.dispose();
  }

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    final repository = AppScope.of(context).repository;
    if (!identical(repository, _observedRepository)) {
      _observedRepository?.changes.removeListener(_recordsChanged);
      _observedRepository = repository;
      repository.changes.addListener(_recordsChanged);
    }
    if (!_initialized) {
      _initialized = true;
      _future = _load(repository);
    }
  }

  void _reload() => setState(() {
    _future = _load(AppScope.of(context).repository);
  });

  Future<void> _refresh() async {
    _reload();
    await _future;
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: Text(tr(context, 'Reports', 'Báo cáo'))),
    body: PagePadding(
      child: FutureBuilder<(Dashboard, DebtAgingReport?)>(
        future: _future,
        builder: (context, snapshot) {
          if (snapshot.connectionState != ConnectionState.done) {
            return const Center(child: CircularProgressIndicator());
          }
          if (snapshot.hasError) {
            return ErrorState(error: snapshot.error!, onRetry: _reload);
          }
          final (d, aging) = snapshot.data!;
          final max = [
            d.periodSales,
            d.periodPurchases,
            d.periodExpenses,
            d.periodNetProfit.abs(),
          ].reduce((a, b) => a > b ? a : b);
          return RefreshIndicator(
            onRefresh: _refresh,
            child: ListView(
              physics: const AlwaysScrollableScrollPhysics(),
              children: [
                PageIntro(
                  title: tr(context, 'Business report', 'Báo cáo kinh doanh'),
                  subtitle: tr(
                    context,
                    'A compact financial pulse',
                    'Tổng quan tài chính nhanh',
                  ),
                ),
                const SizedBox(height: 12),
                SingleChildScrollView(
                  scrollDirection: Axis.horizontal,
                  child: Row(
                    children: [
                      for (final (code, en, vi) in const [
                        ('today', 'Today', 'Hôm nay'),
                        ('week', 'This week', 'Tuần này'),
                        ('month', 'This month', 'Tháng này'),
                        ('year', 'This year', 'Năm nay'),
                        ('all', 'All time', 'Tất cả'),
                        ('custom', 'Custom', 'Tùy chọn ngày'),
                      ])
                        Padding(
                          padding: const EdgeInsets.only(right: 8),
                          child: ChoiceChip(
                            label: Text(tr(context, en, vi)),
                            selected: _period == code,
                            onSelected: (_) {
                              _period = code;
                              _reload();
                            },
                          ),
                        ),
                    ],
                  ),
                ),
                if (_period == 'custom') ...[
                  const SizedBox(height: 10),
                  Row(
                    children: [
                      Expanded(
                        child: OutlinedButton.icon(
                          onPressed: () => _pickDate(isFrom: true),
                          icon: const Icon(Icons.calendar_today, size: 16),
                          label: Text(
                            '${tr(context, 'From', 'Từ ngày')}: ${_formatShortDate(_fromDate)}',
                            overflow: TextOverflow.ellipsis,
                          ),
                        ),
                      ),
                      const SizedBox(width: 8),
                      Expanded(
                        child: OutlinedButton.icon(
                          onPressed: () => _pickDate(isFrom: false),
                          icon: const Icon(Icons.event, size: 16),
                          label: Text(
                            '${tr(context, 'To', 'Đến ngày')}: ${_formatShortDate(_toDate)}',
                            overflow: TextOverflow.ellipsis,
                          ),
                        ),
                      ),
                    ],
                  ),
                ],
                const SizedBox(height: 10),
                Row(
                  children: [
                    Expanded(
                      child: OutlinedButton.icon(
                        onPressed: () => _copySummary(context, d),
                        icon: const Icon(Icons.copy_outlined, size: 18),
                        label: Text(
                          tr(context, 'Copy report', 'Sao chép báo cáo'),
                          overflow: TextOverflow.ellipsis,
                        ),
                      ),
                    ),
                    const SizedBox(width: 8),
                    Expanded(
                      child: OutlinedButton.icon(
                        onPressed: () => _copyCsv(context, d),
                        icon: const Icon(Icons.table_chart_outlined, size: 18),
                        label: Text(
                          tr(context, 'Copy CSV', 'Sao chép CSV'),
                          overflow: TextOverflow.ellipsis,
                        ),
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 18),
                GridView.count(
                  crossAxisCount: 2,
                  shrinkWrap: true,
                  physics: const NeverScrollableScrollPhysics(),
                  crossAxisSpacing: 10,
                  mainAxisSpacing: 10,
                  childAspectRatio: 1.3,
                  children: [
                    MetricCard(
                      label: tr(context, 'Revenue', 'Doanh thu'),
                      value: money(d.periodSales, d.currency),
                      icon: Icons.trending_up,
                    ),
                    MetricCard(
                      label: tr(context, 'Gross profit', 'Lợi nhuận gộp'),
                      value: money(d.periodGrossProfit, d.currency),
                      icon: Icons.show_chart,
                    ),
                    MetricCard(
                      label: tr(
                        context,
                        'Inventory valuation',
                        'Giá trị tồn kho',
                      ),
                      value: money(d.inventoryValuation, d.currency),
                      icon: Icons.inventory_2_outlined,
                    ),
                    MetricCard(
                      label: tr(
                        context,
                        'Operating expense',
                        'Chi phí hoạt động',
                      ),
                      value: money(d.periodExpenses, d.currency),
                      icon: Icons.payments_outlined,
                      accent: TenvoraColors.amber,
                    ),
                    MetricCard(
                      label: tr(context, 'Net profit', 'Lợi nhuận ròng'),
                      value: money(d.periodNetProfit, d.currency),
                      icon: Icons.insights,
                      accent:
                          d.periodNetProfit < 0 ? TenvoraColors.danger : null,
                    ),
                  ],
                ),
                const SizedBox(height: 22),
                Text(
                  tr(context, 'Performance', 'Hiệu quả'),
                  style: Theme.of(context).textTheme.titleLarge,
                ),
                const SizedBox(height: 10),
                PaperCard(
                  child: Column(
                    children: [
                      _Bar(
                        tr(context, 'Sales', 'Doanh thu'),
                        d.periodSales,
                        max,
                        Theme.of(context).colorScheme.primary,
                        d.currency,
                      ),
                      _Bar(
                        tr(context, 'Cost of goods', 'Giá vốn'),
                        d.periodCogs,
                        max,
                        TenvoraColors.amber,
                        d.currency,
                      ),
                      _Bar(
                        tr(context, 'Expenses', 'Chi phí'),
                        d.periodExpenses,
                        max,
                        TenvoraColors.danger,
                        d.currency,
                      ),
                    ],
                  ),
                ),
                const SizedBox(height: 16),
                PaperCard(
                  child: Column(
                    children: [
                      Row(
                        children: [
                          Expanded(
                            child: Text(
                              tr(
                                context,
                                'Customer receivables',
                                'Phải thu khách hàng',
                              ),
                            ),
                          ),
                          Text(
                            money(d.outstandingCustomers, d.currency),
                            style: const TextStyle(fontWeight: FontWeight.w800),
                          ),
                        ],
                      ),
                      const Divider(),
                      Row(
                        children: [
                          Expanded(
                            child: Text(
                              tr(
                                context,
                                'Supplier payables',
                                'Phải trả nhà cung cấp',
                              ),
                            ),
                          ),
                          Text(
                            money(d.outstandingSuppliers, d.currency),
                            style: const TextStyle(fontWeight: FontWeight.w800),
                          ),
                        ],
                      ),
                    ],
                  ),
                ),
                if (aging != null) ...[
                  const SizedBox(height: 16),
                  Text(
                    tr(context, 'Debt aging', 'Tuổi nợ khách hàng'),
                    style: Theme.of(context).textTheme.titleLarge,
                  ),
                  const SizedBox(height: 8),
                  PaperCard(
                    child: Column(
                      children: [
                        Row(
                          children: [
                            Expanded(
                              child: Text(
                                tr(context, 'Total overdue', 'Tổng nợ quá hạn'),
                                style: const TextStyle(
                                  fontWeight: FontWeight.w700,
                                ),
                              ),
                            ),
                            Text(
                              money(aging.totalOverdue, aging.currency),
                              style: TextStyle(
                                fontWeight: FontWeight.w800,
                                color:
                                    aging.totalOverdue > 0
                                        ? TenvoraColors.amber
                                        : null,
                              ),
                            ),
                          ],
                        ),
                        const Divider(),
                        for (final bucket in aging.buckets)
                          Padding(
                            padding: const EdgeInsets.symmetric(vertical: 4),
                            child: Row(
                              children: [
                                Expanded(
                                  child: Text(switch (bucket.key) {
                                    'current' => tr(
                                      context,
                                      'Not overdue',
                                      'Chưa quá hạn',
                                    ),
                                    '1_30' => tr(
                                      context,
                                      '1-30 days',
                                      '1-30 ngày',
                                    ),
                                    '31_60' => tr(
                                      context,
                                      '31-60 days',
                                      '31-60 ngày',
                                    ),
                                    '61_90' => tr(
                                      context,
                                      '61-90 days',
                                      '61-90 ngày',
                                    ),
                                    'over_90' => tr(
                                      context,
                                      'Over 90 days',
                                      'Trên 90 ngày',
                                    ),
                                    _ => bucket.label,
                                  }),
                                ),
                                Text(
                                  money(bucket.amount, aging.currency),
                                  style: const TextStyle(
                                    fontWeight: FontWeight.w700,
                                  ),
                                ),
                              ],
                            ),
                          ),
                      ],
                    ),
                  ),
                ],
              ],
            ),
          );
        },
      ),
    ),
  );
}

class _Bar extends StatelessWidget {
  const _Bar(this.label, this.value, this.max, this.color, this.currency);
  final String label;
  final double value;
  final double max;
  final Color color;
  final String currency;
  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.symmetric(vertical: 8),
    child: Column(
      children: [
        Row(
          children: [
            Expanded(child: Text(label)),
            Text(
              money(value, currency),
              style: const TextStyle(fontWeight: FontWeight.w700),
            ),
          ],
        ),
        const SizedBox(height: 7),
        LinearProgressIndicator(
          value: max <= 0 ? 0 : (value.abs() / max).clamp(0.0, 1.0).toDouble(),
          minHeight: 9,
          borderRadius: BorderRadius.circular(99),
          color: color,
          backgroundColor: color.withValues(alpha: .12),
        ),
      ],
    ),
  );
}

class SettingsScreen extends StatefulWidget {
  const SettingsScreen({super.key});
  @override
  State<SettingsScreen> createState() => _SettingsScreenState();
}

class _SettingsScreenState extends State<SettingsScreen> with ActionGuard {
  final _company = TextEditingController();
  final _name = TextEditingController();
  final _phone = TextEditingController();
  final _bankBin = TextEditingController();
  final _bankAccountNumber = TextEditingController();
  final _bankAccountName = TextEditingController();
  final _receiptFooter = TextEditingController();
  String _currency = 'VND';
  String _type = 'Retail';
  bool _busy = false;
  bool _loaded = false;
  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    final user = AppScope.of(context).user;
    if (!_loaded && user != null) {
      _company.text = user.companyName;
      _name.text = user.fullName ?? '';
      _phone.text = user.phoneNumber ?? '';
      _bankBin.text = user.bankBin ?? '';
      _bankAccountNumber.text = user.bankAccountNumber ?? '';
      _bankAccountName.text = user.bankAccountName ?? '';
      _receiptFooter.text = user.receiptFooter ?? '';
      _currency = user.preferredCurrency;
      _type = user.businessType ?? 'Retail';
      _loaded = true;
    }
  }

  @override
  void dispose() {
    _company.dispose();
    _name.dispose();
    _phone.dispose();
    _bankBin.dispose();
    _bankAccountNumber.dispose();
    _bankAccountName.dispose();
    _receiptFooter.dispose();
    super.dispose();
  }

  Future<void> _save() => runAction(_saveAction);

  Future<void> _saveAction() async {
    setState(() => _busy = true);
    try {
      final app = AppScope.of(context);
      final profile = await app.repository.updateSettings({
        'companyName': _company.text.trim(),
        'preferredCurrency': _currency,
        'businessType': _type,
        'fullName': _name.text.trim(),
        'phoneNumber': _phone.text.trim(),
        'bankBin': _bankBin.text.trim(),
        'bankAccountNumber': _bankAccountNumber.text.trim(),
        'bankAccountName': _bankAccountName.text.trim(),
        'receiptFooter': _receiptFooter.text.trim(),
      });
      await app.updateProfile(profile);
      if (mounted) {
        showMessage(context, tr(context, 'Settings saved', 'Đã lưu cài đặt'));
      }
    } catch (e) {
      if (mounted) showMessage(context, readableError(e), error: true);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _password() => runAction(_passwordAction);

  Future<void> _passwordAction() async {
    final current = TextEditingController();
    final next = TextEditingController();
    final ok = await showDialog<bool>(
      context: context,
      builder:
          (c) => AlertDialog(
            title: Text(tr(context, 'Change password', 'Đổi mật khẩu')),
            content: SingleChildScrollView(
              child: Column(
                mainAxisSize: MainAxisSize.min,
                children: [
                  TextField(
                    controller: current,
                    obscureText: true,
                    decoration: InputDecoration(
                      labelText: tr(
                        context,
                        'Current password',
                        'Mật khẩu hiện tại',
                      ),
                    ),
                  ),
                  const SizedBox(height: 10),
                  TextField(
                    controller: next,
                    obscureText: true,
                    decoration: InputDecoration(
                      labelText: tr(context, 'New password', 'Mật khẩu mới'),
                    ),
                  ),
                ],
              ),
            ),
            actions: [
              TextButton(
                onPressed: () => Navigator.pop(c, false),
                child: Text(tr(context, 'Cancel', 'Hủy')),
              ),
              FilledButton(
                onPressed: () => Navigator.pop(c, true),
                child: Text(tr(context, 'Update', 'Cập nhật')),
              ),
            ],
          ),
    );
    if (!mounted) return;
    if (ok == true) {
      final value = next.text;
      final strong =
          value.length >= 12 &&
          value.contains(RegExp('[A-Z]')) &&
          value.contains(RegExp('[a-z]')) &&
          value.contains(RegExp('[0-9]'));
      if (!strong) {
        showMessage(
          context,
          tr(
            context,
            'Use 12+ characters with upper/lowercase and a number.',
            'Dùng ít nhất 12 ký tự, gồm chữ hoa, chữ thường và số.',
          ),
          error: true,
        );
        return;
      }
      try {
        await AppScope.of(context).repository.setPassword(
          currentPassword: current.text,
          newPassword: next.text,
        );
        if (mounted) {
          showMessage(
            context,
            tr(context, 'Password updated', 'Đã cập nhật mật khẩu'),
          );
        }
      } catch (e) {
        if (mounted) showMessage(context, readableError(e), error: true);
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final app = AppScope.of(context);
    if (app.user == null) return const Scaffold();
    return guardActions(
      Scaffold(
        appBar: AppBar(title: Text(tr(context, 'Settings', 'Cài đặt'))),
        body: PagePadding(
          child: ListView(
            children: [
              PageIntro(
                title: tr(
                  context,
                  'Workspace details',
                  'Thông tin doanh nghiệp',
                ),
                subtitle: app.user!.email,
              ),
              if (app.user!.isAdmin) ...[
                const SizedBox(height: 18),
                TextField(
                  controller: _company,
                  decoration: InputDecoration(
                    labelText: tr(context, 'Company name', 'Tên doanh nghiệp'),
                  ),
                ),
                const SizedBox(height: 12),
                TextField(
                  controller: _name,
                  decoration: InputDecoration(
                    labelText: tr(context, 'Your name', 'Tên của bạn'),
                  ),
                ),
                const SizedBox(height: 12),
                TextField(
                  controller: _phone,
                  decoration: InputDecoration(
                    labelText: tr(context, 'Phone', 'Số điện thoại'),
                  ),
                ),
                const SizedBox(height: 12),
                DropdownButtonFormField<String>(
                  isExpanded: true,
                  initialValue: _type,
                  decoration: InputDecoration(
                    labelText: tr(context, 'Business type', 'Loại hình'),
                  ),
                  items:
                      [
                            'Retail',
                            'Wholesale',
                            'Services',
                            'Food & Beverage',
                            'Other',
                            if (![
                              'Retail',
                              'Wholesale',
                              'Services',
                              'Food & Beverage',
                              'Other',
                            ].contains(_type))
                              _type,
                          ]
                          .map(
                            (v) => DropdownMenuItem(
                              value: v,
                              child: Text(tr(context, v, v)),
                            ),
                          )
                          .toList(),
                  onChanged: (v) => _type = v!,
                ),
                const SizedBox(height: 12),
                DropdownButtonFormField<String>(
                  isExpanded: true,
                  initialValue: _currency,
                  decoration: InputDecoration(
                    labelText: tr(context, 'Base currency', 'Tiền tệ cơ sở'),
                  ),
                  items:
                      {...supportedCurrencies, _currency}
                          .map(
                            (v) => DropdownMenuItem(
                              value: v,
                              child: Text(tr(context, v, v)),
                            ),
                          )
                          .toList(),
                  onChanged: (v) => _currency = v!,
                ),
                const SizedBox(height: 12),
                TextField(
                  controller: _bankBin,
                  maxLength: 16,
                  decoration: InputDecoration(
                    labelText: tr(
                      context,
                      'Bank code / BIN (VietQR)',
                      'Mã ngân hàng / BIN (VietQR)',
                    ),
                    counterText: '',
                  ),
                ),
                const SizedBox(height: 12),
                TextField(
                  controller: _bankAccountNumber,
                  maxLength: 34,
                  decoration: InputDecoration(
                    labelText: tr(
                      context,
                      'Bank account number',
                      'Số tài khoản ngân hàng',
                    ),
                    counterText: '',
                  ),
                ),
                const SizedBox(height: 12),
                TextField(
                  controller: _bankAccountName,
                  maxLength: 120,
                  decoration: InputDecoration(
                    labelText: tr(
                      context,
                      'Account holder name',
                      'Tên chủ tài khoản',
                    ),
                    counterText: '',
                  ),
                ),
                const SizedBox(height: 12),
                TextField(
                  controller: _receiptFooter,
                  maxLength: 300,
                  decoration: InputDecoration(
                    labelText: tr(
                      context,
                      'Receipt footer note',
                      'Lời nhắn cuối phiếu bán hàng',
                    ),
                    counterText: '',
                  ),
                ),
                const SizedBox(height: 18),
                FilledButton(
                  onPressed: _busy ? null : _save,
                  child: Text(tr(context, 'Save changes', 'Lưu thay đổi')),
                ),
              ],
              const SizedBox(height: 22),
              ListTile(
                contentPadding: EdgeInsets.zero,
                leading: const Icon(Icons.language),
                title: Text(tr(context, 'Language', 'Ngôn ngữ')),
                subtitle: Text(languageFor(app.languageCode).name),
                trailing: const Icon(Icons.chevron_right),
                onTap: () => showLanguagePicker(context),
              ),
              Text(
                tr(context, 'Appearance', 'Giao diện'),
                style: Theme.of(context).textTheme.titleLarge,
              ),
              const SizedBox(height: 8),
              Wrap(
                spacing: 8,
                runSpacing: 8,
                children: [
                  for (final option in [
                    (
                      ThemeMode.system,
                      'System',
                      'Hệ thống',
                      Icons.phone_android,
                    ),
                    (
                      ThemeMode.light,
                      'Light',
                      'Sáng',
                      Icons.light_mode_outlined,
                    ),
                    (ThemeMode.dark, 'Dark', 'Tối', Icons.dark_mode_outlined),
                  ])
                    ChoiceChip(
                      label: Text(tr(context, option.$2, option.$3)),
                      avatar: Icon(option.$4, size: 18),
                      selected: app.themeMode == option.$1,
                      onSelected: (_) => app.setTheme(option.$1),
                    ),
                ],
              ),
              const SizedBox(height: 22),
              OutlinedButton.icon(
                onPressed: _password,
                icon: const Icon(Icons.lock_outline),
                label: Text(tr(context, 'Change password', 'Đổi mật khẩu')),
              ),
              const SizedBox(height: 12),
              ListTile(
                leading: const Icon(Icons.privacy_tip_outlined),
                title: Text(tr(context, 'Privacy', 'Quyền riêng tư')),
                onTap:
                    () => Navigator.push(
                      context,
                      MaterialPageRoute(builder: (_) => const PrivacyScreen()),
                    ),
              ),
              OutlinedButton.icon(
                onPressed: _busy ? null : _deleteAccount,
                icon: const Icon(Icons.delete_forever_outlined),
                label: Text(tr(context, 'Delete account', 'Xóa tài khoản')),
              ),
            ],
          ),
        ),
      ),
    );
  }

  Future<void> _deleteAccount() => runAction(_deleteAccountAction);

  Future<void> _deleteAccountAction() async {
    final app = AppScope.of(context);
    final email = app.user!.email;
    String confirmation = '';
    final confirmed = await showDialog<bool>(
      context: context,
      builder:
          (dialogContext) => StatefulBuilder(
            builder:
                (context, setDialogState) => AlertDialog(
                  title: Text(
                    tr(
                      context,
                      'Permanently delete account?',
                      'Xóa vĩnh viễn tài khoản?',
                    ),
                  ),
                  content: SingleChildScrollView(
                    child: Column(
                      mainAxisSize: MainAxisSize.min,
                      children: [
                        Text(
                          tr(
                            context,
                            'Your account and AI conversations will be deleted. If you are the only member, all workspace records and photos will also be deleted. Shared business records remain for other members. Export what you need first. This cannot be undone.',
                            'Tài khoản và hội thoại AI sẽ bị xóa. Nếu bạn là thành viên duy nhất, mọi sổ sách và ảnh của doanh nghiệp cũng bị xóa. Dữ liệu dùng chung được giữ cho thành viên khác. Hãy xuất dữ liệu cần giữ trước. Không thể hoàn tác.',
                          ),
                        ),
                        const SizedBox(height: 16),
                        TextField(
                          autofocus: true,
                          keyboardType: TextInputType.emailAddress,
                          decoration: InputDecoration(
                            labelText: tr(
                              context,
                              'Enter your email to confirm',
                              'Nhập email để xác nhận',
                            ),
                            helperText: email,
                          ),
                          onChanged:
                              (value) =>
                                  setDialogState(() => confirmation = value),
                        ),
                      ],
                    ),
                  ),
                  actions: [
                    TextButton(
                      onPressed: () => Navigator.pop(dialogContext, false),
                      child: Text(tr(context, 'Cancel', 'Hủy')),
                    ),
                    FilledButton(
                      onPressed:
                          confirmation.trim().toLowerCase() ==
                                  email.toLowerCase()
                              ? () => Navigator.pop(dialogContext, true)
                              : null,
                      child: Text(
                        tr(context, 'Delete permanently', 'Xóa vĩnh viễn'),
                      ),
                    ),
                  ],
                ),
          ),
    );
    if (confirmed != true || !mounted) return;
    setState(() => _busy = true);
    try {
      await app.deleteAccount(confirmation);
      if (mounted) Navigator.of(context).popUntil((route) => route.isFirst);
    } catch (error) {
      if (mounted) showMessage(context, readableError(error), error: true);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }
}

class TeamScreen extends StatefulWidget {
  const TeamScreen({super.key});
  @override
  State<TeamScreen> createState() => _TeamScreenState();
}

class _TeamScreenState extends State<TeamScreen> with ActionGuard {
  late Future<List<AdminUser>> _future;
  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    _future = AppScope.of(context).repository.users();
  }

  void _reload() => setState(() {
    _future = AppScope.of(context).repository.users();
  });
  Future<void> _add() => runAction(_addAction);

  Future<void> _addAction() async {
    final email = TextEditingController();
    final password = TextEditingController();
    String role = 'ReadOnly';
    final ok = await showDialog<bool>(
      context: context,
      builder:
          (c) => StatefulBuilder(
            builder:
                (c, setLocal) => AlertDialog(
                  scrollable: true,
                  title: Text(
                    tr(context, 'Add team member', 'Thêm thành viên'),
                  ),
                  content: Column(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      TextField(
                        controller: email,
                        keyboardType: TextInputType.emailAddress,
                        decoration: InputDecoration(
                          labelText: tr(context, 'Email', 'Email'),
                        ),
                      ),
                      const SizedBox(height: 10),
                      TextField(
                        controller: password,
                        obscureText: true,
                        decoration: InputDecoration(
                          labelText: tr(
                            context,
                            'Temporary password',
                            'Mật khẩu tạm thời',
                          ),
                          helperText: tr(
                            context,
                            '12+ characters, upper/lowercase and a number',
                            'Ít nhất 12 ký tự, chữ hoa, chữ thường và số',
                          ),
                        ),
                      ),
                      const SizedBox(height: 10),
                      DropdownButtonFormField<String>(
                        initialValue: role,
                        decoration: InputDecoration(
                          labelText: tr(context, 'Role', 'Vai trò'),
                        ),
                        items:
                            const ['OperationsManager', 'ReadOnly']
                                .map(
                                  (v) => DropdownMenuItem(
                                    value: v,
                                    child: Text(tr(context, v, v)),
                                  ),
                                )
                                .toList(),
                        onChanged: (v) => setLocal(() => role = v!),
                      ),
                    ],
                  ),
                  actions: [
                    TextButton(
                      onPressed: () => Navigator.pop(c, false),
                      child: Text(tr(context, 'Cancel', 'Hủy')),
                    ),
                    FilledButton(
                      onPressed: () => Navigator.pop(c, true),
                      child: Text(tr(context, 'Add', 'Thêm')),
                    ),
                  ],
                ),
          ),
    );
    if (!mounted) return;
    if (ok == true) {
      final value = password.text;
      final strong =
          value.length >= 12 &&
          value.contains(RegExp('[A-Z]')) &&
          value.contains(RegExp('[a-z]')) &&
          value.contains(RegExp('[0-9]'));
      if (!email.text.contains('@') || !strong) {
        showMessage(
          context,
          tr(
            context,
            'Enter a valid email and a strong temporary password.',
            'Nhập email hợp lệ và mật khẩu tạm thời đủ mạnh.',
          ),
          error: true,
        );
        return;
      }
      try {
        await AppScope.of(context).repository.createUser({
          'email': email.text.trim(),
          'password': password.text,
          'role': role,
          'preferredCurrency': AppScope.of(context).user!.preferredCurrency,
        });
        _reload();
      } catch (e) {
        if (mounted) showMessage(context, readableError(e), error: true);
      }
    }
  }

  @override
  Widget build(BuildContext context) => guardActions(
    Scaffold(
      appBar: AppBar(title: Text(tr(context, 'Team', 'Nhóm'))),
      floatingActionButton: FloatingActionButton.extended(
        onPressed: _add,
        icon: const Icon(Icons.person_add_alt),
        label: Text(tr(context, 'Member', 'Thành viên')),
      ),
      body: PagePadding(
        child: FutureBuilder<List<AdminUser>>(
          future: _future,
          builder: (context, snapshot) {
            if (snapshot.connectionState != ConnectionState.done) {
              return const Center(child: CircularProgressIndicator());
            }
            if (snapshot.hasError) {
              return ErrorState(error: snapshot.error!, onRetry: _reload);
            }
            return ListView.separated(
              itemCount: snapshot.data!.length,
              separatorBuilder: (_, _) => const SizedBox(height: 8),
              itemBuilder: (_, i) {
                final u = snapshot.data![i];
                return PaperCard(
                  child: Row(
                    children: [
                      CircleAvatar(
                        child: Text(u.email.characters.first.toUpperCase()),
                      ),
                      const SizedBox(width: 12),
                      Expanded(
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Text(
                              u.email,
                              style: const TextStyle(
                                fontWeight: FontWeight.w800,
                              ),
                            ),
                            Text(
                              tr(context, u.role, u.role),
                              style: Theme.of(context).textTheme.bodySmall,
                            ),
                          ],
                        ),
                      ),
                      Switch(
                        value: u.isActive,
                        onChanged:
                            (_) => runAction(() async {
                              try {
                                await AppScope.of(
                                  context,
                                ).repository.toggleUser(u.id);
                                if (mounted) _reload();
                              } catch (e) {
                                if (context.mounted) {
                                  showMessage(
                                    context,
                                    readableError(e),
                                    error: true,
                                  );
                                }
                              }
                            }),
                      ),
                    ],
                  ),
                );
              },
            );
          },
        ),
      ),
    ),
  );
}

class AuditScreen extends StatefulWidget {
  const AuditScreen({super.key});
  @override
  State<AuditScreen> createState() => _AuditScreenState();
}

class _AuditScreenState extends State<AuditScreen> {
  late Future<List<AuditEntry>> _future;
  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    _future = AppScope.of(context).repository.audit();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: Text(tr(context, 'Audit log', 'Nhật ký kiểm toán'))),
    body: PagePadding(
      child: FutureBuilder<List<AuditEntry>>(
        future: _future,
        builder: (context, snapshot) {
          if (snapshot.connectionState != ConnectionState.done) {
            return const Center(child: CircularProgressIndicator());
          }
          if (snapshot.hasError) {
            return ErrorState(
              error: snapshot.error!,
              onRetry:
                  () => setState(() {
                    _future = AppScope.of(context).repository.audit();
                  }),
            );
          }
          final items = snapshot.data!;
          if (items.isEmpty) {
            return EmptyState(
              icon: Icons.history,
              title: tr(context, 'No audit events', 'Chưa có sự kiện'),
              message: tr(
                context,
                'Business changes will appear here.',
                'Thay đổi dữ liệu sẽ hiện tại đây.',
              ),
            );
          }
          return ListView.separated(
            itemCount: items.length,
            separatorBuilder: (_, _) => const SizedBox(height: 8),
            itemBuilder: (_, i) {
              final a = items[i];
              return PaperCard(
                child: Row(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    CircleAvatar(
                      radius: 18,
                      child: const Icon(Icons.history, size: 18),
                    ),
                    const SizedBox(width: 12),
                    Expanded(
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Text(
                            '${tr(context, a.action, a.action)} ${tr(context, a.entityType, a.entityType)}',
                            style: const TextStyle(fontWeight: FontWeight.w800),
                          ),
                          Text(
                            '${a.origin} · ${a.performedBy}',
                            style: Theme.of(context).textTheme.bodySmall,
                          ),
                          if (a.notes?.isNotEmpty == true) Text(a.notes!),
                        ],
                      ),
                    ),
                    Text(
                      compactDate(a.timestamp),
                      style: Theme.of(context).textTheme.bodySmall,
                    ),
                  ],
                ),
              );
            },
          );
        },
      ),
    ),
  );
}

class ImportScreen extends StatefulWidget {
  const ImportScreen({super.key});
  @override
  State<ImportScreen> createState() => _ImportScreenState();
}

class _ImportScreenState extends State<ImportScreen> {
  List<List<dynamic>> _rows = [];
  String _kind = 'Customers';
  String? _name;
  bool _busy = false;
  int _done = 0;
  Future<void> _pick() async {
    final result = await FilePicker.pickFiles(
      type: FileType.custom,
      allowedExtensions: ['csv'],
    );
    if (result.isEmpty) return;
    final file = result.single;
    final bytes = await file.readAsBytes();
    try {
      final csv = Csv(dynamicTyping: false).decode(utf8.decode(bytes));
      setState(() {
        _rows = csv;
        _name = file.name;
        _done = 0;
      });
    } catch (e) {
      if (mounted) {
        showMessage(
          context,
          tr(context, 'Could not read that CSV.', 'Không thể đọc tệp CSV.'),
          error: true,
        );
      }
    }
  }

  Future<void> _import() async {
    if (_rows.length < 2) return;
    setState(() {
      _busy = true;
      _done = 0;
    });
    final headers =
        _rows.first.map((e) => e.toString().trim().toLowerCase()).toList();
    String cell(List<dynamic> row, String key) {
      final i = headers.indexOf(key);
      return i >= 0 && i < row.length ? row[i].toString().trim() : '';
    }

    try {
      final repo = AppScope.of(context).repository;
      final customers =
          _kind == 'Sales' ? await repo.allCustomers() : <Customer>[];
      final suppliers =
          _kind == 'Purchases' ? await repo.allSuppliers() : <Supplier>[];
      final products =
          (_kind == 'Sales' || _kind == 'Purchases')
              ? await repo.allProducts()
              : <Product>[];
      final rows =
          _rows
              .skip(1)
              .where((row) => row.any((value) => '$value'.trim().isNotEmpty))
              .toList();
      final groups = <String, List<List<dynamic>>>{};
      for (var i = 0; i < rows.length; i++) {
        final ref =
            (_kind == 'Sales' || _kind == 'Purchases')
                ? cell(rows[i], 'documentref')
                : '';
        groups.putIfAbsent(ref.isEmpty ? 'row-$i' : ref, () => []).add(rows[i]);
      }
      for (final group in groups.entries) {
        final first = group.value.first;
        if (_kind == 'Customers') {
          await repo.createCustomer({
            'name': cell(first, 'name'),
            'phone': cell(first, 'phone'),
            'email': cell(first, 'email'),
            'address': cell(first, 'address'),
            'notes': cell(first, 'notes'),
          });
        } else if (_kind == 'Suppliers') {
          await repo.createSupplier({
            'name': cell(first, 'name'),
            'phone': cell(first, 'phone'),
            'email': cell(first, 'email'),
            'address': cell(first, 'address'),
            'notes': cell(first, 'notes'),
          });
        } else if (_kind == 'Products') {
          await repo.createProduct({
            'name': cell(first, 'name'),
            'sku': cell(first, 'sku'),
            'unit': cell(first, 'unit').isEmpty ? 'item' : cell(first, 'unit'),
            'defaultPrice': numberOf(cell(first, 'defaultprice'), locale: 'en'),
            'costPrice': numberOf(cell(first, 'costprice'), locale: 'en'),
            'stockQuantity': numberOf(
              cell(first, 'stockquantity'),
              locale: 'en',
            ),
            'minStockLevel':
                cell(first, 'minstocklevel').isEmpty
                    ? null
                    : numberOf(cell(first, 'minstocklevel'), locale: 'en'),
            'trackInventory': true,
          });
        } else if (_kind == 'Expenses') {
          await repo.createExpense({
            'category':
                cell(first, 'category').isEmpty
                    ? 'Other'
                    : cell(first, 'category'),
            'amount': numberOf(cell(first, 'amount'), locale: 'en'),
            'expenseDate':
                DateTime.tryParse(cell(first, 'date'))?.toIso8601String(),
            'description': cell(first, 'description'),
          });
        } else if (_kind == 'Sales') {
          final matches =
              customers
                  .where(
                    (c) =>
                        c.name.toLowerCase() ==
                        cell(first, 'customer').toLowerCase(),
                  )
                  .toList();
          if (matches.isEmpty) {
            throw Exception('Customer not found: ${cell(first, 'customer')}');
          }
          final lines = <Json>[];
          for (final row in group.value) {
            final found =
                products
                    .where(
                      (p) =>
                          (cell(row, 'sku').isNotEmpty &&
                              p.sku?.toLowerCase() ==
                                  cell(row, 'sku').toLowerCase()) ||
                          p.name.toLowerCase() ==
                              cell(row, 'product').toLowerCase(),
                    )
                    .toList();
            if (found.isEmpty) {
              throw Exception('Product not found: ${cell(row, 'product')}');
            }
            final p = found.first;
            lines.add({
              'productId': p.id,
              'quantity': numberOf(cell(row, 'quantity'), locale: 'en'),
              'unitPrice':
                  cell(row, 'unitprice').isEmpty
                      ? p.defaultPrice
                      : numberOf(cell(row, 'unitprice'), locale: 'en'),
            });
          }
          await repo.createSale({
            'customerId': matches.first.id,
            'items': lines,
            'paymentAmount': numberOf(cell(first, 'paidamount'), locale: 'en'),
            'paymentMethod':
                cell(first, 'paymentmethod').isEmpty
                    ? 'Other'
                    : cell(first, 'paymentmethod'),
            'soldAt': DateTime.tryParse(cell(first, 'date'))?.toIso8601String(),
            'notes': '${cell(first, 'notes')} Import: ${group.key}'.trim(),
          });
        } else {
          final matches =
              suppliers
                  .where(
                    (s) =>
                        s.name.toLowerCase() ==
                        cell(first, 'supplier').toLowerCase(),
                  )
                  .toList();
          if (matches.isEmpty) {
            throw Exception('Supplier not found: ${cell(first, 'supplier')}');
          }
          final lines = <Json>[];
          for (final row in group.value) {
            final found =
                products
                    .where(
                      (p) =>
                          (cell(row, 'sku').isNotEmpty &&
                              p.sku?.toLowerCase() ==
                                  cell(row, 'sku').toLowerCase()) ||
                          p.name.toLowerCase() ==
                              cell(row, 'product').toLowerCase(),
                    )
                    .toList();
            final p = found.isEmpty ? null : found.first;
            lines.add({
              'productId': p?.id,
              'description':
                  cell(row, 'description').isEmpty
                      ? (p?.name ?? cell(row, 'product'))
                      : cell(row, 'description'),
              'unit':
                  cell(row, 'unit').isEmpty
                      ? (p?.unit ?? 'item')
                      : cell(row, 'unit'),
              'quantity': numberOf(cell(row, 'quantity'), locale: 'en'),
              'unitCost': numberOf(cell(row, 'unitcost'), locale: 'en'),
            });
          }
          await repo.createPurchase({
            'supplierId': matches.first.id,
            'items': lines,
            'paymentAmount': numberOf(cell(first, 'paidamount'), locale: 'en'),
            'paymentMethod':
                cell(first, 'paymentmethod').isEmpty
                    ? 'Other'
                    : cell(first, 'paymentmethod'),
            'purchasedAt':
                DateTime.tryParse(cell(first, 'date'))?.toIso8601String(),
            'notes': '${cell(first, 'notes')} Import: ${group.key}'.trim(),
          });
        }
        if (mounted) setState(() => _done++);
      }
      if (mounted) {
        showMessage(
          context,
          tr(context, 'Import complete', 'Nhập dữ liệu hoàn tất'),
        );
      }
    } catch (e) {
      if (mounted) showMessage(context, readableError(e), error: true);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: Text(tr(context, 'Import data', 'Nhập dữ liệu'))),
    body: PagePadding(
      child: ListView(
        children: [
          PageIntro(
            title: tr(context, 'CSV import', 'Nhập từ CSV'),
            subtitle: tr(
              context,
              'Import contacts, catalog and financial documents.',
              'Nhập danh bạ, danh mục và chứng từ tài chính.',
            ),
          ),
          const SizedBox(height: 18),
          DropdownButtonFormField<String>(
            initialValue: _kind,
            decoration: InputDecoration(
              labelText: tr(context, 'Record type', 'Loại dữ liệu'),
            ),
            items:
                [
                      'Customers',
                      'Suppliers',
                      'Products',
                      'Expenses',
                      'Sales',
                      'Purchases',
                    ]
                    .map(
                      (value) => DropdownMenuItem(
                        value: value,
                        child: Text(tr(context, value, value)),
                      ),
                    )
                    .toList(),
            onChanged:
                (v) => setState(() {
                  _kind = v!;
                  _rows = [];
                  _name = null;
                }),
          ),
          const SizedBox(height: 14),
          OutlinedButton.icon(
            onPressed: _busy ? null : _pick,
            icon: const Icon(Icons.file_open_outlined),
            label: Text(
              _name ?? tr(context, 'Choose CSV file', 'Chọn tệp CSV'),
            ),
          ),
          const SizedBox(height: 14),
          if (_rows.isNotEmpty)
            PaperCard(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    '${_rows.length - 1} ${tr(context, 'rows ready', 'dòng sẵn sàng')}',
                    style: Theme.of(context).textTheme.titleLarge,
                  ),
                  const SizedBox(height: 6),
                  Text(
                    tr(
                      context,
                      'Header names follow the web CSV templates. Sales and purchases group rows by documentRef.',
                      'Tên cột theo mẫu CSV trên web. Bán hàng và nhập hàng được nhóm theo documentRef.',
                    ),
                  ),
                  if (_busy) ...[
                    const SizedBox(height: 12),
                    LinearProgressIndicator(
                      value:
                          (_rows.length - 1) <= 0
                              ? 0
                              : (_done / (_rows.length - 1))
                                  .clamp(0.0, 1.0)
                                  .toDouble(),
                    ),
                  ],
                ],
              ),
            ),
          const SizedBox(height: 16),
          FilledButton.icon(
            onPressed: _busy || _rows.length < 2 ? null : _import,
            icon: const Icon(Icons.upload),
            label: Text(tr(context, 'Import records', 'Nhập bản ghi')),
          ),
        ],
      ),
    ),
  );
}
