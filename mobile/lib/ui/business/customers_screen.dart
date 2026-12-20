import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../../core/utils/formatters.dart';
import '../../data/tenvora_repository.dart';
import '../../domain/models.dart';
import '../../state/app_controller.dart';
import '../widgets/common.dart';
import '../widgets/action_guard.dart';
import '../widgets/search_controller.dart';
import 'receipt_preview_sheet.dart';
import 'sales_screen.dart';

class CustomersScreen extends StatefulWidget {
  const CustomersScreen({
    super.key,
    this.initialOnlyWithDebt = false,
    this.embedded = false,
  });
  final bool initialOnlyWithDebt;
  final bool embedded;
  @override
  State<CustomersScreen> createState() => _CustomersScreenState();
}

class _CustomersScreenState extends State<CustomersScreen> {
  late final _search = DebouncedSearchController(() {
    if (!mounted) return;
    _page = 1;
    _reload();
  });
  late Future<PagedResult<Customer>> _future;
  TenvoraRepository? _observedRepository;
  bool _ready = false;
  String _status = 'Active';
  late bool _onlyWithDebt = widget.initialOnlyWithDebt;
  int _page = 1;

  void _recordsChanged() {
    if (mounted) _reload();
  }

  @override
  void dispose() {
    _observedRepository?.changes.removeListener(_recordsChanged);
    _search.dispose();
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
    if (!_ready) {
      _ready = true;
      _load();
    }
  }

  void _load() {
    _future = AppScope.of(context).repository.customers(
      search: _search.text,
      status: _status == 'All' ? '' : _status,
      page: _page,
      hasBalance: _onlyWithDebt ? true : null,
      sort: _onlyWithDebt ? 'balance_desc' : null,
    );
  }

  void _reload() => setState(_load);

  Future<void> _edit([Customer? customer]) async {
    final changed = await showModalBottomSheet<bool>(
      context: context,
      isScrollControlled: true,
      useSafeArea: true,
      builder: (_) => _CustomerForm(customer: customer),
    );
    if (mounted && changed == true) _reload();
  }

  Future<void> _collectDebt(Customer customer) async {
    final saved = await showCustomerPaymentDialog(context, customer);
    if (mounted && saved) _reload();
  }

  Future<void> _openDetail(Customer customer) async {
    final changed = await Navigator.push<bool>(
      context,
      MaterialPageRoute(
        builder:
            (_) => CustomerDetailScreen(
              customerId: customer.id,
              initialCustomer: customer,
            ),
      ),
    );
    if (mounted && changed == true) _reload();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar:
        widget.embedded
            ? null
            : AppBar(title: Text(tr(context, 'Customers', 'Khách hàng'))),
    floatingActionButton:
        AppScope.of(context).user!.canManage
            ? FloatingActionButton.extended(
              onPressed: () => _edit(),
              icon: const Icon(Icons.add),
              label: Text(tr(context, 'Customer', 'Khách hàng')),
            )
            : null,
    body: PagePadding(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          OfflineCacheBanner(onRetry: _reload),
          TextField(
            controller: _search,
            textInputAction: TextInputAction.search,
            onSubmitted: (_) => _search.searchNow(),
            decoration: InputDecoration(
              hintText: tr(context, 'Search customers', 'Tìm khách hàng'),
              prefixIcon: const Icon(Icons.search),
              suffixIcon: IconButton(
                tooltip: tr(context, 'Search', 'Tìm kiếm'),
                onPressed: () {
                  _page = 1;
                  _reload();
                },
                icon: const Icon(Icons.arrow_forward),
              ),
            ),
          ),
          const SizedBox(height: 10),
          SegmentedButton<String>(
            segments: [
              ButtonSegment(
                value: 'Active',
                label: Text(tr(context, 'Active', 'Đang hoạt động')),
              ),
              ButtonSegment(
                value: 'Archived',
                label: Text(tr(context, 'Archived', 'Đã lưu trữ')),
              ),
              ButtonSegment(
                value: 'All',
                label: Text(tr(context, 'All', 'Tất cả')),
              ),
            ],
            selected: {_status},
            onSelectionChanged: (v) {
              _status = v.first;
              _page = 1;
              _reload();
            },
          ),
          const SizedBox(height: 8),
          Align(
            alignment: Alignment.centerLeft,
            child: FilterChip(
              selected: _onlyWithDebt,
              avatar: const Icon(
                Icons.account_balance_wallet_outlined,
                size: 18,
              ),
              label: Text(tr(context, 'With debt', 'Đang nợ')),
              onSelected: (selected) {
                setState(() {
                  _onlyWithDebt = selected;
                  _page = 1;
                  _load();
                });
              },
            ),
          ),
          const SizedBox(height: 10),
          Expanded(
            child: FutureBuilder<PagedResult<Customer>>(
              future: _future,
              builder: (context, snapshot) {
                if (snapshot.connectionState != ConnectionState.done) {
                  return const Center(child: CircularProgressIndicator());
                }
                if (snapshot.hasError) {
                  return ErrorState(error: snapshot.error!, onRetry: _reload);
                }
                final result = snapshot.data!;
                final items = result.items;
                final currency =
                    items.isNotEmpty
                        ? items.first.currency
                        : (AppScope.of(context).user?.preferredCurrency ??
                            'VND');
                final totalOutstanding = result.totalOutstanding;
                if (items.isEmpty) {
                  return EmptyState(
                    action:
                        _page > 1
                            ? TextButton(
                              onPressed: () {
                                _page = 1;
                                _reload();
                              },
                              child: Text(tr(context, 'Try again', 'Thử lại')),
                            )
                            : null,
                    icon: Icons.people_outline,
                    title: tr(
                      context,
                      'No customers found',
                      'Không tìm thấy khách hàng',
                    ),
                    message: tr(
                      context,
                      'Add a customer to start recording sales.',
                      'Thêm khách hàng để bắt đầu ghi nhận bán hàng.',
                    ),
                  );
                }
                final showBanner =
                    totalOutstanding != null && totalOutstanding > 0;
                return RefreshIndicator(
                  onRefresh: () async {
                    _reload();
                    await _future;
                  },
                  child: ListView.separated(
                    itemCount:
                        items.length +
                        (showBanner ? 1 : 0) +
                        (result.totalPages > 1 ? 1 : 0),
                    separatorBuilder: (_, _) => const SizedBox(height: 8),
                    itemBuilder: (context, index) {
                      if (showBanner && index == 0) {
                        return PaperCard(
                          child: Row(
                            children: [
                              const Icon(Icons.account_balance_wallet_outlined),
                              const SizedBox(width: 10),
                              Expanded(
                                child: Text(
                                  tr(
                                    context,
                                    'Total owed',
                                    'Tổng khách đang nợ',
                                  ),
                                  style: const TextStyle(
                                    fontWeight: FontWeight.w600,
                                  ),
                                ),
                              ),
                              Text(
                                money(totalOutstanding, currency),
                                style: TextStyle(
                                  fontWeight: FontWeight.w800,
                                  color: Theme.of(context).colorScheme.error,
                                ),
                              ),
                            ],
                          ),
                        );
                      }
                      final itemIndex = showBanner ? index - 1 : index;
                      if (itemIndex == items.length) {
                        return CompactPager(
                          page: result.page,
                          totalPages: result.totalPages,
                          onChanged: (value) {
                            _page = value;
                            _reload();
                          },
                        );
                      }
                      final c = items[itemIndex];
                      return PaperCard(
                        onTap: () => _openDetail(c),
                        child: Row(
                          children: [
                            CircleAvatar(
                              child: Text(
                                c.name.isEmpty
                                    ? '?'
                                    : c.name.characters.first.toUpperCase(),
                              ),
                            ),
                            const SizedBox(width: 12),
                            Expanded(
                              child: Column(
                                crossAxisAlignment: CrossAxisAlignment.start,
                                children: [
                                  Text(
                                    c.name,
                                    style: const TextStyle(
                                      fontWeight: FontWeight.w700,
                                    ),
                                  ),
                                  if (c.phone?.isNotEmpty ?? false)
                                    Text(
                                      c.phone!,
                                      style:
                                          Theme.of(context).textTheme.bodySmall,
                                    ),
                                  Text(
                                    '${c.salesCount} ${tr(context, 'sales', 'giao dịch')}',
                                    style:
                                        Theme.of(context).textTheme.bodySmall,
                                  ),
                                ],
                              ),
                            ),
                            Column(
                              crossAxisAlignment: CrossAxisAlignment.end,
                              children: [
                                Text(
                                  money(c.outstandingBalance, c.currency),
                                  style: TextStyle(
                                    fontWeight: FontWeight.w800,
                                    color:
                                        c.outstandingBalance > 0
                                            ? Theme.of(
                                              context,
                                            ).colorScheme.error
                                            : null,
                                  ),
                                ),
                                Text(
                                  tr(context, 'outstanding', 'còn nợ'),
                                  style: Theme.of(context).textTheme.bodySmall,
                                ),
                                if (c.outstandingBalance > 0 &&
                                    AppScope.of(context).user!.canManage) ...[
                                  const SizedBox(height: 6),
                                  OutlinedButton.icon(
                                    style: OutlinedButton.styleFrom(
                                      minimumSize: const Size(0, 36),
                                      padding: const EdgeInsets.symmetric(
                                        horizontal: 10,
                                        vertical: 4,
                                      ),
                                      tapTargetSize:
                                          MaterialTapTargetSize.shrinkWrap,
                                    ),
                                    onPressed: () => _collectDebt(c),
                                    icon: const Icon(
                                      Icons.payments_outlined,
                                      size: 16,
                                    ),
                                    label: Text(
                                      tr(context, 'Collect', 'Thu nợ'),
                                    ),
                                  ),
                                ],
                              ],
                            ),
                          ],
                        ),
                      );
                    },
                  ),
                );
              },
            ),
          ),
        ],
      ),
    ),
  );
}

class _CustomerForm extends StatefulWidget {
  const _CustomerForm({this.customer});
  final Customer? customer;
  @override
  State<_CustomerForm> createState() => _CustomerFormState();
}

class _CustomerFormState extends State<_CustomerForm> with ActionGuard {
  final _form = GlobalKey<FormState>();
  late final TextEditingController _name = TextEditingController(
    text: widget.customer?.name,
  );
  late final TextEditingController _phone = TextEditingController(
    text: widget.customer?.phone,
  );
  late final TextEditingController _email = TextEditingController(
    text: widget.customer?.email,
  );
  late final TextEditingController _address = TextEditingController(
    text: widget.customer?.address,
  );
  late final TextEditingController _notes = TextEditingController(
    text: widget.customer?.notes,
  );
  late String _status = widget.customer?.status ?? 'Active';
  bool _busy = false;

  @override
  void dispose() {
    _name.dispose();
    _phone.dispose();
    _email.dispose();
    _address.dispose();
    _notes.dispose();
    super.dispose();
  }

  Future<void> _save() => runAction(() => _saveAction());

  Future<void> _saveAction() async {
    if (!(_form.currentState?.validate() ?? false)) return;
    setState(() => _busy = true);
    try {
      final input = {
        'name': _name.text.trim(),
        'phone': _phone.text.trim(),
        'email': _email.text.trim(),
        'address': _address.text.trim(),
        'notes': _notes.text.trim(),
        'status': _status,
      };
      final repo = AppScope.of(context).repository;
      if (widget.customer == null) {
        await repo.createCustomer(input);
      } else {
        await repo.updateCustomer(widget.customer!.id, {
          ...input,
          if (widget.customer!.updatedAt != null)
            'expectedUpdatedAtUtc': widget.customer!.updatedAt,
        });
      }
      if (mounted) Navigator.pop(context, true);
    } catch (e) {
      if (mounted) showMessage(context, readableError(e), error: true);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _remove() => runAction(() => _removeAction());

  Future<void> _removeAction() async {
    if (!await confirm(
      context,
      title: tr(context, 'Remove customer?', 'Xóa khách hàng?'),
      message: tr(
        context,
        'Records with transactions are archived for safety.',
        'Hồ sơ có giao dịch sẽ được lưu trữ an toàn.',
      ),
      destructive: true,
    )) {
      return;
    }
    if (!mounted) return;
    try {
      await AppScope.of(context).repository.deleteCustomer(widget.customer!.id);
      if (mounted) Navigator.pop(context, true);
    } catch (e) {
      if (mounted) showMessage(context, readableError(e), error: true);
    }
  }

  Future<void> _payAccount() => runAction(() => _payAccountAction());

  Future<void> _payAccountAction() async {
    final saved = await showCustomerPaymentDialog(context, widget.customer!);
    if (saved && mounted) Navigator.pop(context, true);
  }

  @override
  Widget build(BuildContext context) => guardActions(
    Padding(
      padding: EdgeInsets.fromLTRB(
        20,
        16,
        20,
        MediaQuery.viewInsetsOf(context).bottom + 24,
      ),
      child: SingleChildScrollView(
        child: Form(
          key: _form,
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Row(
                children: [
                  Expanded(
                    child: Text(
                      widget.customer == null
                          ? tr(context, 'New customer', 'Khách hàng mới')
                          : tr(context, 'Edit customer', 'Sửa khách hàng'),
                      style: Theme.of(context).textTheme.headlineSmall,
                    ),
                  ),
                  IconButton(
                    tooltip: tr(context, 'Close', 'Đóng'),
                    onPressed: () => Navigator.pop(context),
                    icon: const Icon(Icons.close),
                  ),
                ],
              ),
              const SizedBox(height: 16),
              TextFormField(
                controller: _name,
                decoration: InputDecoration(
                  labelText: tr(context, 'Name', 'Tên'),
                ),
                validator:
                    (v) =>
                        (v?.trim().isEmpty ?? true)
                            ? tr(context, 'Required', 'Bắt buộc')
                            : null,
              ),
              const SizedBox(height: 12),
              TextFormField(
                controller: _phone,
                keyboardType: TextInputType.phone,
                decoration: InputDecoration(
                  labelText: tr(context, 'Phone', 'Số điện thoại'),
                ),
              ),
              const SizedBox(height: 12),
              TextFormField(
                controller: _email,
                keyboardType: TextInputType.emailAddress,
                decoration: InputDecoration(
                  labelText: tr(context, 'Email', 'Email'),
                ),
              ),
              const SizedBox(height: 12),
              TextFormField(
                controller: _address,
                decoration: InputDecoration(
                  labelText: tr(context, 'Address', 'Địa chỉ'),
                ),
              ),
              const SizedBox(height: 12),
              TextFormField(
                controller: _notes,
                maxLines: 3,
                decoration: InputDecoration(
                  labelText: tr(context, 'Notes', 'Ghi chú'),
                ),
              ),
              if (widget.customer != null) ...[
                const SizedBox(height: 12),
                DropdownButtonFormField<String>(
                  initialValue: _status,
                  decoration: InputDecoration(
                    labelText: tr(context, 'Status', 'Trạng thái'),
                  ),
                  items:
                      const ['Active', 'Archived']
                          .map(
                            (v) => DropdownMenuItem(
                              value: v,
                              child: Text(tr(context, v, v)),
                            ),
                          )
                          .toList(),
                  onChanged: (v) => _status = v!,
                ),
              ],
              const SizedBox(height: 20),
              FilledButton(
                onPressed: _busy ? null : _save,
                child: Text(tr(context, 'Save customer', 'Lưu khách hàng')),
              ),
              if (widget.customer != null)
                OutlinedButton.icon(
                  onPressed:
                      _busy
                          ? null
                          : () => Navigator.push(
                            context,
                            MaterialPageRoute(
                              builder:
                                  (_) => CustomerStatementScreen(
                                    customer: widget.customer!,
                                  ),
                            ),
                          ),
                  icon: const Icon(Icons.description_outlined),
                  label: Text(tr(context, 'View statement', 'Xem sao kê')),
                ),
              if (widget.customer != null &&
                  widget.customer!.outstandingBalance > 0)
                OutlinedButton.icon(
                  onPressed: _busy ? null : _payAccount,
                  icon: const Icon(Icons.payments_outlined),
                  label: Text(
                    tr(
                      context,
                      'Record account payment',
                      'Ghi nhận thanh toán công nợ',
                    ),
                  ),
                ),
              if (widget.customer != null)
                TextButton(
                  onPressed: _busy ? null : _remove,
                  style: TextButton.styleFrom(
                    foregroundColor: Theme.of(context).colorScheme.error,
                  ),
                  child: Text(tr(context, 'Remove customer', 'Xóa khách hàng')),
                ),
            ],
          ),
        ),
      ),
    ),
  );
}

class CustomerStatementScreen extends StatefulWidget {
  const CustomerStatementScreen({super.key, required this.customer});
  final Customer customer;
  @override
  State<CustomerStatementScreen> createState() =>
      _CustomerStatementScreenState();
}

class _CustomerStatementScreenState extends State<CustomerStatementScreen> {
  late Future<Json> _future;
  DateTime? _from;
  DateTime? _to;
  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    _load();
  }

  void _load() {
    _future = AppScope.of(
      context,
    ).repository.customerStatement(widget.customer.id, from: _from, to: _to);
  }

  Future<void> _date(bool from) async {
    final value = await showDatePicker(
      context: context,
      initialDate:
          from
              ? (_from ?? DateTime.now().subtract(const Duration(days: 30)))
              : (_to ?? DateTime.now()),
      firstDate: DateTime(2020),
      lastDate: DateTime.now(),
    );
    if (value != null) {
      setState(() {
        if (from) {
          _from = value;
        } else {
          _to = value;
        }
        _load();
      });
    }
  }

  Future<void> _collectDebt(double balance, String currency) async {
    final amount = TextEditingController(
      text: editableMoneyText(balance, currency),
    );
    var method = 'Cash';
    final ok = await showDialog<bool>(
      context: context,
      builder:
          (c) => StatefulBuilder(
            builder:
                (c, setLocal) => AlertDialog(
                  scrollable: true,
                  title: Text(tr(context, 'Collect debt', 'Thu nợ')),
                  content: Column(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      TextField(
                        controller: amount,
                        keyboardType: const TextInputType.numberWithOptions(
                          decimal: true,
                        ),
                        inputFormatters: [
                          CurrencyInputFormatter(currency: currency),
                        ],
                        decoration: InputDecoration(
                          labelText: tr(context, 'Amount', 'Số tiền'),
                        ),
                      ),
                      const SizedBox(height: 10),
                      DropdownButtonFormField<String>(
                        isExpanded: true,
                        initialValue: method,
                        decoration: InputDecoration(
                          labelText: tr(context, 'Method', 'Phương thức'),
                        ),
                        items:
                            const ['Cash', 'Bank transfer', 'Card', 'Other']
                                .map(
                                  (v) => DropdownMenuItem(
                                    value: v,
                                    child: Text(tr(context, v, v)),
                                  ),
                                )
                                .toList(),
                        onChanged: (v) => setLocal(() => method = v!),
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
                      child: Text(tr(context, 'Record', 'Ghi nhận')),
                    ),
                  ],
                ),
          ),
    );
    final rawAmount = amount.text;
    amount.dispose();
    if (!mounted || ok != true) return;
    try {
      await AppScope.of(context).repository.recordCustomerPayment(
        widget.customer.id,
        {'amount': numberOf(rawAmount, currency: currency), 'method': method},
      );
      if (mounted) {
        setState(_load);
        showMessage(context, tr(context, 'Payment recorded', 'Đã ghi nhận'));
      }
    } catch (e) {
      if (mounted) showMessage(context, readableError(e), error: true);
    }
  }

  Future<void> _copyStatement(Json body) async {
    final app = AppScope.of(context);
    final text = buildStatementShareText(
      customer: widget.customer,
      statement: body,
      user: app.user,
      isVietnamese: app.languageCode == 'vi',
      from: _from,
      to: _to,
    );
    await Clipboard.setData(ClipboardData(text: text));
    if (mounted) {
      showMessage(
        context,
        tr(
          context,
          'Statement copied for Zalo / SMS',
          'Đã sao chép sao kê để gửi Zalo',
        ),
      );
    }
  }

  @override
  Widget build(BuildContext context) {
    final canManage = AppScope.of(context).user?.canManage ?? false;
    return Scaffold(
      appBar: AppBar(
        title: Text(tr(context, 'Customer statement', 'Sao kê khách hàng')),
      ),
      body: PagePadding(
        child: FutureBuilder<Json>(
          future: _future,
          builder: (context, snapshot) {
            if (snapshot.connectionState != ConnectionState.done) {
              return const Center(child: CircularProgressIndicator());
            }
            if (snapshot.hasError) {
              return ErrorState(
                error: snapshot.error!,
                onRetry: () => setState(_load),
              );
            }
            final body = snapshot.data!;
            final entries = jsonList(body['entries']);
            final currency = widget.customer.currency;
            final totalDebits = jsonDouble(body['totalDebits']);
            final totalCredits = jsonDouble(body['totalCredits']);
            final closingBalance = jsonDouble(body['closingBalance']);
            return ListView(
              children: [
                PageIntro(
                  title: widget.customer.name,
                  subtitle: tr(
                    context,
                    'Account activity and running balance',
                    'Giao dịch và số dư công nợ',
                  ),
                ),
                const SizedBox(height: 14),
                Wrap(
                  spacing: 8,
                  runSpacing: 8,
                  children: [
                    OutlinedButton.icon(
                      onPressed: () => _date(true),
                      icon: const Icon(Icons.calendar_today, size: 17),
                      label: Text(
                        _from == null
                            ? tr(context, 'From', 'Từ ngày')
                            : compactDate(_from!),
                      ),
                    ),
                    OutlinedButton.icon(
                      onPressed: () => _date(false),
                      icon: const Icon(Icons.event, size: 17),
                      label: Text(
                        _to == null
                            ? tr(context, 'To', 'Đến ngày')
                            : compactDate(_to!),
                      ),
                    ),
                    if (_from != null || _to != null)
                      TextButton(
                        onPressed:
                            () => setState(() {
                              _from = null;
                              _to = null;
                              _load();
                            }),
                        child: Text(tr(context, 'Clear', 'Xoá lọc')),
                      ),
                  ],
                ),
                const SizedBox(height: 14),
                LayoutBuilder(
                  builder: (context, constraints) {
                    final cards = [
                      MetricCard(
                        label: tr(context, 'Debits', 'Phát sinh nợ'),
                        value: money(totalDebits, currency),
                        icon: Icons.north_east,
                      ),
                      MetricCard(
                        label: tr(context, 'Credits', 'Thanh toán'),
                        value: money(totalCredits, currency),
                        icon: Icons.south_west,
                      ),
                      MetricCard(
                        label: tr(context, 'Closing', 'Số dư cuối'),
                        value: money(closingBalance, currency),
                        icon: Icons.account_balance_wallet_outlined,
                      ),
                    ];
                    if (constraints.maxWidth < 460) {
                      return Column(
                        crossAxisAlignment: CrossAxisAlignment.stretch,
                        children: [
                          for (var i = 0; i < cards.length; i++) ...[
                            cards[i],
                            if (i < cards.length - 1) const SizedBox(height: 8),
                          ],
                        ],
                      );
                    }
                    return Row(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        for (var i = 0; i < cards.length; i++) ...[
                          Expanded(child: cards[i]),
                          if (i < cards.length - 1) const SizedBox(width: 8),
                        ],
                      ],
                    );
                  },
                ),
                const SizedBox(height: 12),
                Wrap(
                  spacing: 8,
                  runSpacing: 8,
                  children: [
                    if (canManage && closingBalance > 0)
                      FilledButton.icon(
                        onPressed: () => _collectDebt(closingBalance, currency),
                        icon: const Icon(Icons.payments_outlined),
                        label: Text(tr(context, 'Collect debt', 'Thu nợ')),
                      ),
                    OutlinedButton.icon(
                      onPressed: () => _copyStatement(body),
                      icon: const Icon(Icons.copy_outlined),
                      label: Text(
                        tr(context, 'Copy statement', 'Sao chép sao kê'),
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 16),
                if (entries.isEmpty)
                  EmptyState(
                    icon: Icons.description_outlined,
                    title: tr(
                      context,
                      'No statement entries',
                      'Không có dòng sao kê',
                    ),
                    message: tr(
                      context,
                      'Try a different date range.',
                      'Thử khoảng thời gian khác.',
                    ),
                  )
                else
                  ...entries.map(
                    (entry) => Padding(
                      padding: const EdgeInsets.only(bottom: 8),
                      child: PaperCard(
                        child: Row(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Expanded(
                              child: Column(
                                crossAxisAlignment: CrossAxisAlignment.start,
                                children: [
                                  Text(
                                    '${entry['description'] ?? entry['type'] ?? ''}',
                                    style: const TextStyle(
                                      fontWeight: FontWeight.w800,
                                    ),
                                  ),
                                  Text(
                                    '${entry['reference'] ?? ''} · ${entry['date'] == null ? '' : compactDate(DateTime.tryParse('${entry['date']}') ?? DateTime.now())}',
                                    style:
                                        Theme.of(context).textTheme.bodySmall,
                                  ),
                                ],
                              ),
                            ),
                            const SizedBox(width: 8),
                            Flexible(
                              child: Column(
                                crossAxisAlignment: CrossAxisAlignment.end,
                                children: [
                                  Text(
                                    jsonDouble(entry['debit']) > 0
                                        ? money(
                                          jsonDouble(entry['debit']),
                                          currency,
                                        )
                                        : '-${money(jsonDouble(entry['credit']), currency)}',
                                    textAlign: TextAlign.end,
                                    style: const TextStyle(
                                      fontWeight: FontWeight.w700,
                                    ),
                                  ),
                                  Text(
                                    money(
                                      jsonDouble(entry['runningBalance']),
                                      currency,
                                    ),
                                    textAlign: TextAlign.end,
                                    style:
                                        Theme.of(context).textTheme.bodySmall,
                                  ),
                                ],
                              ),
                            ),
                          ],
                        ),
                      ),
                    ),
                  ),
              ],
            );
          },
        ),
      ),
    );
  }
}

class CustomerDetailScreen extends StatefulWidget {
  const CustomerDetailScreen({
    super.key,
    required this.customerId,
    this.initialCustomer,
  });

  final String customerId;
  final Customer? initialCustomer;

  @override
  State<CustomerDetailScreen> createState() => _CustomerDetailScreenState();
}

class _CustomerDetailScreenState extends State<CustomerDetailScreen>
    with ActionGuard {
  late Future<Json> _future;
  bool _ready = false;
  bool _changed = false;

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    if (!_ready) {
      _ready = true;
      _load();
    }
  }

  void _load() {
    _future = AppScope.of(context).repository.customerDetail(widget.customerId);
  }

  void _reload() => setState(_load);

  Future<void> _editCustomer(Customer customer) async {
    final updated = await showModalBottomSheet<bool>(
      context: context,
      isScrollControlled: true,
      useSafeArea: true,
      builder: (_) => _CustomerForm(customer: customer),
    );
    if (mounted && updated == true) {
      _changed = true;
      _reload();
    }
  }

  Future<void> _collectDebt(Customer customer) =>
      runAction(() => _collectDebtAction(customer));

  Future<void> _collectDebtAction(Customer customer) async {
    final currency =
        customer.currency.isNotEmpty
            ? customer.currency
            : (AppScope.of(context).user?.preferredCurrency ?? 'VND');
    final amount = TextEditingController(
      text: editableMoneyText(customer.outstandingBalance, currency),
    );
    String method = 'Cash';
    final ok = await showDialog<bool>(
      context: context,
      builder:
          (c) => StatefulBuilder(
            builder:
                (c, setLocal) => AlertDialog(
                  scrollable: true,
                  title: Text(tr(context, 'Collect debt', 'Thu nợ')),
                  content: Column(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      TextField(
                        controller: amount,
                        keyboardType: const TextInputType.numberWithOptions(
                          decimal: true,
                        ),
                        inputFormatters: [
                          CurrencyInputFormatter(currency: currency),
                        ],
                        decoration: InputDecoration(
                          labelText: tr(context, 'Amount', 'Số tiền'),
                        ),
                      ),
                      const SizedBox(height: 10),
                      DropdownButtonFormField<String>(
                        isExpanded: true,
                        initialValue: method,
                        decoration: InputDecoration(
                          labelText: tr(context, 'Method', 'Phương thức'),
                        ),
                        items:
                            const ['Cash', 'Bank transfer', 'Card', 'Other']
                                .map(
                                  (v) => DropdownMenuItem(
                                    value: v,
                                    child: Text(tr(context, v, v)),
                                  ),
                                )
                                .toList(),
                        onChanged: (v) => setLocal(() => method = v!),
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
                      child: Text(tr(context, 'Record', 'Ghi nhận')),
                    ),
                  ],
                ),
          ),
    );
    final rawAmount = amount.text;
    amount.dispose();
    if (!mounted || ok != true) return;
    try {
      await AppScope.of(context).repository.recordCustomerPayment(customer.id, {
        'amount': numberOf(rawAmount, currency: currency),
        'method': method,
      });
      if (mounted) {
        _changed = true;
        _reload();
        showMessage(context, tr(context, 'Payment recorded', 'Đã ghi nhận'));
      }
    } catch (e) {
      if (mounted) showMessage(context, readableError(e), error: true);
    }
  }

  Future<void> _showReminderDialog(Customer customer, List<Sale> sales) async {
    final app = AppScope.of(context);
    final message = buildDebtReminderShareText(
      customer: customer,
      sales: sales,
      user: app.user,
      isVietnamese: app.languageCode == 'vi',
    );
    await showDialog<void>(
      context: context,
      builder:
          (c) => AlertDialog(
            scrollable: true,
            title: Text(tr(context, 'Debt reminder', 'Nhắc nợ')),
            content: Column(
              mainAxisSize: MainAxisSize.min,
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                if (customer.phone?.isNotEmpty ?? false) ...[
                  Text(
                    '${tr(context, 'Phone', 'Số điện thoại')}: ${customer.phone}',
                    style: const TextStyle(fontWeight: FontWeight.w700),
                  ),
                  const SizedBox(height: 8),
                ],
                SelectableText(message),
              ],
            ),
            actions: [
              TextButton(
                onPressed: () => Navigator.pop(c),
                child: Text(tr(context, 'Close', 'Đóng')),
              ),
              FilledButton.icon(
                onPressed: () async {
                  await Clipboard.setData(ClipboardData(text: message));
                  if (c.mounted) Navigator.pop(c);
                  if (mounted) {
                    showMessage(context, tr(context, 'Copied', 'Đã sao chép'));
                  }
                },
                icon: const Icon(Icons.copy, size: 18),
                label: Text(tr(context, 'Copy message', 'Sao chép tin nhắn')),
              ),
            ],
          ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final canManage = AppScope.of(context).user?.canManage ?? false;
    return PopScope(
      canPop: false,
      onPopInvokedWithResult: (didPop, _) {
        if (!didPop) Navigator.pop(context, _changed);
      },
      child: guardActions(
        FutureBuilder<Json>(
          future: _future,
          builder: (context, snapshot) {
            final data = snapshot.data;
            final customer =
                data != null && data['customer'] is Map
                    ? Customer.fromJson(
                      Map<String, dynamic>.from(data['customer'] as Map),
                    )
                    : widget.initialCustomer;
            final sales =
                data != null && data['sales'] is List
                    ? (data['sales'] as List)
                        .whereType<Map>()
                        .map((e) => Sale.fromJson(Map<String, dynamic>.from(e)))
                        .toList()
                    : const <Sale>[];

            return Scaffold(
              appBar: AppBar(
                title: Text(
                  customer?.name ?? tr(context, 'Customer', 'Khách hàng'),
                ),
                actions: [
                  if (customer != null)
                    IconButton(
                      tooltip: tr(context, 'View statement', 'Xem đối chiếu'),
                      onPressed:
                          () => Navigator.push(
                            context,
                            MaterialPageRoute(
                              builder:
                                  (_) => CustomerStatementScreen(
                                    customer: customer,
                                  ),
                            ),
                          ),
                      icon: const Icon(Icons.description_outlined),
                    ),
                  if (canManage && customer != null)
                    IconButton(
                      tooltip: tr(context, 'Edit customer', 'Sửa khách hàng'),
                      onPressed: () => _editCustomer(customer),
                      icon: const Icon(Icons.edit_outlined),
                    ),
                ],
              ),
              body:
                  snapshot.connectionState != ConnectionState.done &&
                          customer == null
                      ? const Center(child: CircularProgressIndicator())
                      : snapshot.hasError
                      ? ErrorState(error: snapshot.error!, onRetry: _reload)
                      : customer == null
                      ? EmptyState(
                        icon: Icons.person_outline,
                        title: tr(
                          context,
                          'No customers found',
                          'Không tìm thấy khách hàng',
                        ),
                        message: '',
                      )
                      : RefreshIndicator(
                        onRefresh: () async {
                          _reload();
                          await _future;
                        },
                        child: PagePadding(
                          child: ListView(
                            children: [
                              PaperCard(
                                child: Column(
                                  crossAxisAlignment: CrossAxisAlignment.start,
                                  children: [
                                    Text(
                                      tr(context, 'Due', 'Còn nợ'),
                                      style:
                                          Theme.of(context).textTheme.bodySmall,
                                    ),
                                    const SizedBox(height: 4),
                                    Text(
                                      customer.outstandingBalance > 0
                                          ? money(
                                            customer.outstandingBalance,
                                            customer.currency,
                                          )
                                          : tr(
                                            context,
                                            'No balance due',
                                            'Không còn nợ',
                                          ),
                                      style: Theme.of(
                                        context,
                                      ).textTheme.headlineMedium?.copyWith(
                                        fontWeight: FontWeight.w800,
                                        color:
                                            customer.outstandingBalance > 0
                                                ? Theme.of(
                                                  context,
                                                ).colorScheme.error
                                                : Theme.of(
                                                  context,
                                                ).colorScheme.primary,
                                      ),
                                    ),
                                    if (customer.phone?.isNotEmpty ??
                                        false) ...[
                                      const SizedBox(height: 6),
                                      Text(
                                        customer.phone!,
                                        style:
                                            Theme.of(
                                              context,
                                            ).textTheme.bodySmall,
                                      ),
                                    ],
                                    const SizedBox(height: 14),
                                    Wrap(
                                      spacing: 8,
                                      runSpacing: 8,
                                      children: [
                                        if (canManage &&
                                            customer.outstandingBalance > 0)
                                          FilledButton.icon(
                                            onPressed:
                                                () => _collectDebt(customer),
                                            icon: const Icon(
                                              Icons.payments_outlined,
                                            ),
                                            label: Text(
                                              tr(
                                                context,
                                                'Collect debt',
                                                'Thu nợ',
                                              ),
                                            ),
                                          ),
                                        if (canManage)
                                          OutlinedButton.icon(
                                            onPressed: () async {
                                              final created = await Navigator.push<
                                                bool
                                              >(
                                                context,
                                                MaterialPageRoute(
                                                  builder:
                                                      (_) =>
                                                          const SaleFormScreen(),
                                                ),
                                              );
                                              if (mounted && created == true) {
                                                _changed = true;
                                                _reload();
                                              }
                                            },
                                            icon: const Icon(
                                              Icons.point_of_sale_outlined,
                                            ),
                                            label: Text(
                                              tr(context, 'Sales', 'Bán hàng'),
                                            ),
                                          ),
                                        if (customer.outstandingBalance > 0)
                                          OutlinedButton.icon(
                                            onPressed:
                                                () => _showReminderDialog(
                                                  customer,
                                                  sales,
                                                ),
                                            icon: const Icon(
                                              Icons.phone_outlined,
                                            ),
                                            label: Text(
                                              tr(
                                                context,
                                                'Remind / Call',
                                                'Nhắc nợ / Gọi',
                                              ),
                                            ),
                                          ),
                                      ],
                                    ),
                                  ],
                                ),
                              ),
                              const SizedBox(height: 18),
                              Text(
                                tr(
                                  context,
                                  'Sales & payments',
                                  'Lịch sử mua & thanh toán',
                                ),
                                style: Theme.of(context).textTheme.titleLarge,
                              ),
                              const SizedBox(height: 10),
                              if (sales.isEmpty)
                                EmptyState(
                                  icon: Icons.receipt_long_outlined,
                                  title: tr(
                                    context,
                                    'No activity yet',
                                    'Chưa có hoạt động',
                                  ),
                                  message: '',
                                )
                              else
                                ...sales.map(
                                  (s) => Padding(
                                    padding: const EdgeInsets.only(bottom: 8),
                                    child: PaperCard(
                                      onTap: () async {
                                        await Navigator.push(
                                          context,
                                          MaterialPageRoute(
                                            builder:
                                                (_) => SaleDetailScreen(
                                                  saleId: s.id,
                                                ),
                                          ),
                                        );
                                        if (mounted) _reload();
                                      },
                                      child: Row(
                                        children: [
                                          Expanded(
                                            child: Column(
                                              crossAxisAlignment:
                                                  CrossAxisAlignment.start,
                                              children: [
                                                Text(
                                                  s.saleNumber,
                                                  style: const TextStyle(
                                                    fontWeight: FontWeight.w700,
                                                  ),
                                                ),
                                                Text(
                                                  shortDate(s.soldAt),
                                                  style:
                                                      Theme.of(
                                                        context,
                                                      ).textTheme.bodySmall,
                                                ),
                                              ],
                                            ),
                                          ),
                                          Column(
                                            crossAxisAlignment:
                                                CrossAxisAlignment.end,
                                            children: [
                                              Text(
                                                money(
                                                  s.totalAmount,
                                                  s.currency,
                                                ),
                                                style: const TextStyle(
                                                  fontWeight: FontWeight.w700,
                                                ),
                                              ),
                                              if (s.outstandingBalance > 0)
                                                Text(
                                                  '${tr(context, 'Due', 'Còn nợ')}: ${money(s.outstandingBalance, s.currency)}',
                                                  style: TextStyle(
                                                    fontSize: 12,
                                                    color:
                                                        Theme.of(
                                                          context,
                                                        ).colorScheme.error,
                                                  ),
                                                ),
                                            ],
                                          ),
                                        ],
                                      ),
                                    ),
                                  ),
                                ),
                            ],
                          ),
                        ),
                      ),
            );
          },
        ),
      ),
    );
  }
}

Future<bool> showCustomerPaymentDialog(
  BuildContext context,
  Customer customer,
) async {
  final saved = await showDialog<bool>(
    context: context,
    builder: (_) => _CustomerPaymentDialog(customer: customer),
  );
  return saved == true;
}

class _CustomerPaymentDialog extends StatefulWidget {
  const _CustomerPaymentDialog({required this.customer});
  final Customer customer;

  @override
  State<_CustomerPaymentDialog> createState() => _CustomerPaymentDialogState();
}

class _CustomerPaymentDialogState extends State<_CustomerPaymentDialog> {
  late final String _currency =
      widget.customer.currency.isNotEmpty
          ? widget.customer.currency
          : 'VND';
  late final _amount = TextEditingController(
    text: editableMoneyText(widget.customer.outstandingBalance, _currency),
  );
  String _method = 'Cash';
  String? _error;
  bool _saving = false;

  @override
  void dispose() {
    _amount.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    final parsed = numberOf(_amount.text, currency: _currency);
    if (parsed <= 0) {
      setState(
        () =>
            _error = tr(
              context,
              'Enter an amount greater than 0.',
              'Nhập số tiền lớn hơn 0.',
            ),
      );
      return;
    }
    if (parsed > widget.customer.outstandingBalance) {
      setState(
        () =>
            _error = tr(
              context,
              'Amount cannot exceed the balance due.',
              'Số tiền không thể vượt quá số nợ còn lại.',
            ),
      );
      return;
    }

    setState(() {
      _saving = true;
      _error = null;
    });
    try {
      await AppScope.of(context).repository.recordCustomerPayment(
        widget.customer.id,
        {'amount': parsed, 'method': _method},
      );
      if (mounted) Navigator.pop(context, true);
    } catch (e) {
      if (mounted) {
        setState(() {
          _error = readableError(e);
          _saving = false;
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final currency =
        widget.customer.currency.isNotEmpty
            ? widget.customer.currency
            : (AppScope.of(context).user?.preferredCurrency ?? 'VND');
    return AlertDialog(
      scrollable: true,
      title: Text(tr(context, 'Customer payment', 'Thanh toán khách hàng')),
      content: Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          TextField(
            controller: _amount,
            keyboardType: const TextInputType.numberWithOptions(decimal: true),
            inputFormatters: [CurrencyInputFormatter(currency: currency)],
            decoration: InputDecoration(
              labelText: tr(context, 'Amount', 'Số tiền'),
              errorText: _error,
            ),
          ),
          const SizedBox(height: 10),
          DropdownButtonFormField<String>(
            initialValue: _method,
            decoration: InputDecoration(
              labelText: tr(context, 'Method', 'Phương thức'),
            ),
            items:
                const ['Cash', 'Bank transfer', 'Card', 'Other']
                    .map(
                      (v) => DropdownMenuItem(
                        value: v,
                        child: Text(tr(context, v, v)),
                      ),
                    )
                    .toList(),
            onChanged: (v) {
              if (v != null) setState(() => _method = v);
            },
          ),
        ],
      ),
      actions: [
        TextButton(
          onPressed: _saving ? null : () => Navigator.pop(context, false),
          child: Text(tr(context, 'Cancel', 'Hủy')),
        ),
        FilledButton(
          onPressed: _saving ? null : _submit,
          child: Text(tr(context, 'Record', 'Ghi nhận')),
        ),
      ],
    );
  }
}
