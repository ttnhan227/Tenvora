import 'package:flutter/material.dart';

import '../../core/utils/formatters.dart';
import '../../data/tenvora_repository.dart';
import '../../domain/models.dart';
import '../../state/app_controller.dart';
import '../widgets/common.dart';
import '../widgets/search_controller.dart';
import 'purchases_screen.dart';

Future<bool?> _showSupplierEditorSheet(BuildContext context, [Supplier? s]) {
  final name = TextEditingController(text: s?.name);
  final phone = TextEditingController(text: s?.phone);
  final email = TextEditingController(text: s?.email);
  final address = TextEditingController(text: s?.address);
  final notes = TextEditingController(text: s?.notes);
  String status = s?.status ?? 'Active';
  final form = GlobalKey<FormState>();
  bool busy = false;
  return showModalBottomSheet<bool>(
    context: context,
    isScrollControlled: true,
    useSafeArea: true,
    builder:
        (c) => StatefulBuilder(
          builder:
              (c, setLocal) => Padding(
                padding: EdgeInsets.fromLTRB(
                  20,
                  16,
                  20,
                  MediaQuery.viewInsetsOf(c).bottom + 24,
                ),
                child: SingleChildScrollView(
                  child: Form(
                    key: form,
                    child: Column(
                      mainAxisSize: MainAxisSize.min,
                      crossAxisAlignment: CrossAxisAlignment.stretch,
                      children: [
                        Text(
                          s == null
                              ? tr(context, 'New supplier', 'Nhà cung cấp mới')
                              : tr(
                                context,
                                'Edit supplier',
                                'Sửa nhà cung cấp',
                              ),
                          style: Theme.of(context).textTheme.headlineSmall,
                        ),
                        const SizedBox(height: 16),
                        TextFormField(
                          controller: name,
                          decoration: InputDecoration(
                            labelText: tr(context, 'Name', 'Tên'),
                          ),
                          validator:
                              (v) =>
                                  (v?.trim().isEmpty ?? true)
                                      ? tr(context, 'Required', 'Bắt buộc')
                                      : null,
                        ),
                        const SizedBox(height: 10),
                        TextField(
                          controller: phone,
                          decoration: InputDecoration(
                            labelText: tr(context, 'Phone', 'Số điện thoại'),
                          ),
                        ),
                        const SizedBox(height: 10),
                        TextField(
                          controller: email,
                          decoration: InputDecoration(
                            labelText: tr(context, 'Email', 'Email'),
                          ),
                        ),
                        const SizedBox(height: 10),
                        TextField(
                          controller: address,
                          decoration: InputDecoration(
                            labelText: tr(c, 'Address', 'Địa chỉ'),
                          ),
                        ),
                        const SizedBox(height: 10),
                        TextField(
                          controller: notes,
                          maxLines: 2,
                          decoration: InputDecoration(
                            labelText: tr(c, 'Notes', 'Ghi chú'),
                          ),
                        ),
                        if (s != null)
                          SwitchListTile(
                            title: Text(tr(c, 'Active', 'Đang hoạt động')),
                            value: status == 'Active',
                            onChanged:
                                busy
                                    ? null
                                    : (value) => setLocal(
                                      () =>
                                          status =
                                              value ? 'Active' : 'Archived',
                                    ),
                          ),
                        const SizedBox(height: 18),
                        FilledButton(
                          onPressed:
                              busy
                                  ? null
                                  : () async {
                                    if (busy ||
                                        !(form.currentState?.validate() ??
                                            false)) {
                                      return;
                                    }
                                    setLocal(() => busy = true);
                                    try {
                                      final input = {
                                        'name': name.text.trim(),
                                        'phone': phone.text.trim(),
                                        'email': email.text.trim(),
                                        'address': address.text.trim(),
                                        'notes': notes.text.trim(),
                                        'status': status,
                                      };
                                      if (s == null) {
                                        await AppScope.of(
                                          context,
                                        ).repository.createSupplier(input);
                                      } else {
                                        await AppScope.of(context).repository
                                            .updateSupplier(s.id, {
                                              ...input,
                                              if (s.updatedAt != null)
                                                'expectedUpdatedAtUtc':
                                                    s.updatedAt,
                                            });
                                      }
                                      if (c.mounted) Navigator.pop(c, true);
                                    } catch (e) {
                                      if (c.mounted) {
                                        showMessage(
                                          c,
                                          readableError(e),
                                          error: true,
                                        );
                                        setLocal(() => busy = false);
                                      }
                                    }
                                  },
                          child: Text(
                            busy
                                ? tr(context, 'Saving…', 'Đang lưu…')
                                : tr(
                                  context,
                                  'Save supplier',
                                  'Lưu nhà cung cấp',
                                ),
                          ),
                        ),
                        if (s != null)
                          TextButton(
                            onPressed:
                                busy
                                    ? null
                                    : () async {
                                      if (busy) return;
                                      setLocal(() => busy = true);
                                      if (!await confirm(
                                        c,
                                        title: tr(
                                          c,
                                          'Remove supplier?',
                                          'Xóa nhà cung cấp?',
                                        ),
                                        message: tr(
                                          c,
                                          'Suppliers with purchases are archived.',
                                          'Nhà cung cấp có giao dịch sẽ được lưu trữ.',
                                        ),
                                        destructive: true,
                                      )) {
                                        if (c.mounted) {
                                          setLocal(() => busy = false);
                                        }
                                        return;
                                      }
                                      if (!c.mounted) return;
                                      try {
                                        await AppScope.of(
                                          c,
                                        ).repository.deleteSupplier(s.id);
                                        if (c.mounted) Navigator.pop(c, true);
                                      } catch (e) {
                                        if (c.mounted) {
                                          showMessage(
                                            c,
                                            readableError(e),
                                            error: true,
                                          );
                                          setLocal(() => busy = false);
                                        }
                                      }
                                    },
                            style: TextButton.styleFrom(
                              foregroundColor: Theme.of(c).colorScheme.error,
                            ),
                            child: Text(
                              tr(c, 'Remove supplier', 'Xóa nhà cung cấp'),
                            ),
                          ),
                        if (busy) const LinearProgressIndicator(),
                      ],
                    ),
                  ),
                ),
              ),
        ),
  );
}

Future<bool> _showSupplierPaymentSheet(
  BuildContext context,
  Supplier supplier,
) async {
  final amount = TextEditingController(
    text: editableMoneyText(supplier.outstandingBalance, supplier.currency),
  );
  final reference = TextEditingController();
  final notes = TextEditingController();
  String method = 'Bank transfer';
  bool busy = false;
  final saved = await showModalBottomSheet<bool>(
    context: context,
    isScrollControlled: true,
    useSafeArea: true,
    builder:
        (c) => StatefulBuilder(
          builder:
              (c, setLocal) => Padding(
                padding: EdgeInsets.fromLTRB(
                  20,
                  16,
                  20,
                  MediaQuery.viewInsetsOf(c).bottom + 24,
                ),
                child: SingleChildScrollView(
                  child: Column(
                    mainAxisSize: MainAxisSize.min,
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      Text(
                        tr(c, 'Pay supplier', 'Trả nợ NCC'),
                        style: Theme.of(c).textTheme.headlineSmall,
                      ),
                      const SizedBox(height: 6),
                      Text(
                        '${supplier.name} · ${tr(c, 'We owe', 'Còn nợ NCC')}: ${money(supplier.outstandingBalance, supplier.currency)}',
                        style: Theme.of(c).textTheme.bodySmall,
                      ),
                      const SizedBox(height: 14),
                      TextField(
                        controller: amount,
                        keyboardType: const TextInputType.numberWithOptions(
                          decimal: true,
                        ),
                        inputFormatters: [
                          CurrencyInputFormatter(currency: supplier.currency),
                        ],
                        decoration: InputDecoration(
                          labelText: tr(c, 'Amount', 'Số tiền'),
                        ),
                      ),
                      const SizedBox(height: 10),
                      DropdownButtonFormField<String>(
                        initialValue: method,
                        decoration: InputDecoration(
                          labelText: tr(c, 'Method', 'Phương thức'),
                        ),
                        items:
                            const ['Bank transfer', 'Cash', 'Card', 'Other']
                                .map(
                                  (v) => DropdownMenuItem(
                                    value: v,
                                    child: Text(tr(c, v, v)),
                                  ),
                                )
                                .toList(),
                        onChanged:
                            busy
                                ? null
                                : (v) => setLocal(() => method = v ?? method),
                      ),
                      const SizedBox(height: 10),
                      TextField(
                        controller: reference,
                        decoration: InputDecoration(
                          labelText: tr(
                            c,
                            'Reference (optional)',
                            'Mã tham chiếu (tùy chọn)',
                          ),
                        ),
                      ),
                      const SizedBox(height: 10),
                      TextField(
                        controller: notes,
                        maxLines: 2,
                        decoration: InputDecoration(
                          labelText: tr(c, 'Notes', 'Ghi chú'),
                        ),
                      ),
                      const SizedBox(height: 16),
                      FilledButton(
                        onPressed:
                            busy
                                ? null
                                : () async {
                                  final parsed = numberOf(
                                    amount.text,
                                    currency: supplier.currency,
                                  );
                                  if (parsed <= 0) {
                                    showMessage(
                                      c,
                                      tr(
                                        c,
                                        'Enter a valid amount',
                                        'Nhập số tiền hợp lệ',
                                      ),
                                      error: true,
                                    );
                                    return;
                                  }
                                  setLocal(() => busy = true);
                                  try {
                                    await AppScope.of(context).repository
                                        .recordSupplierPayment(supplier.id, {
                                          'amount': parsed,
                                          'method': method,
                                          if (reference.text.trim().isNotEmpty)
                                            'reference': reference.text.trim(),
                                          if (notes.text.trim().isNotEmpty)
                                            'notes': notes.text.trim(),
                                        });
                                    if (c.mounted) Navigator.pop(c, true);
                                  } catch (e) {
                                    if (c.mounted) {
                                      showMessage(
                                        c,
                                        readableError(e),
                                        error: true,
                                      );
                                      setLocal(() => busy = false);
                                    }
                                  }
                                },
                        child: Text(
                          busy
                              ? tr(c, 'Saving…', 'Đang lưu…')
                              : tr(c, 'Confirm payment', 'Xác nhận thanh toán'),
                        ),
                      ),
                      if (busy) const LinearProgressIndicator(),
                    ],
                  ),
                ),
              ),
        ),
  );
  return saved == true;
}

class SuppliersScreen extends StatefulWidget {
  const SuppliersScreen({super.key});
  @override
  State<SuppliersScreen> createState() => _SuppliersScreenState();
}

class _SuppliersScreenState extends State<SuppliersScreen> {
  late final _search = DebouncedSearchController(() {
    if (!mounted) return;
    _page = 1;
    _reload();
  });
  late Future<PagedResult<Supplier>> _future;
  TenvoraRepository? _observedRepository;
  bool _ready = false;
  int _page = 1;
  String _status = 'Active';
  bool _onlyWithBalance = false;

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
    _future = AppScope.of(context).repository.suppliers(
      search: _search.text,
      page: _page,
      status: _status == 'All' ? '' : _status,
      hasBalance: _onlyWithBalance ? true : null,
      sort: _onlyWithBalance ? 'balance_desc' : null,
    );
  }

  void _reload() => setState(_load);

  Future<void> _refresh() async {
    _reload();
    await _future;
  }

  Future<void> _create() async {
    final saved = await _showSupplierEditorSheet(context);
    if (mounted && saved == true) _reload();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: Text(tr(context, 'Suppliers', 'Nhà cung cấp'))),
    floatingActionButton:
        AppScope.of(context).user!.canManage
            ? FloatingActionButton.extended(
              onPressed: _create,
              icon: const Icon(Icons.add),
              label: Text(tr(context, 'Supplier', 'Nhà cung cấp')),
            )
            : null,
    body: PagePadding(
      child: Column(
        children: [
          TextField(
            controller: _search,
            onSubmitted: (_) => _search.searchNow(),
            decoration: InputDecoration(
              hintText: tr(context, 'Search suppliers', 'Tìm nhà cung cấp'),
              prefixIcon: const Icon(Icons.search),
            ),
          ),
          const SizedBox(height: 10),
          LayoutBuilder(
            builder: (context, constraints) {
              final balanceChip = FilterChip(
                selected: _onlyWithBalance,
                label: Text(tr(context, 'With balance', 'Đang nợ')),
                onSelected: (selected) {
                  _onlyWithBalance = selected;
                  _page = 1;
                  _reload();
                },
              );
              final statusDropdown = DropdownButtonFormField<String>(
                isExpanded: true,
                initialValue: _status,
                decoration: InputDecoration(
                  labelText: tr(context, 'Status', 'Trạng thái'),
                ),
                items:
                    ['Active', 'Archived', 'All']
                        .map(
                          (value) => DropdownMenuItem(
                            value: value,
                            child: Text(tr(context, value, value)),
                          ),
                        )
                        .toList(),
                onChanged: (value) {
                  _status = value!;
                  _page = 1;
                  _reload();
                },
              );
              if (constraints.maxWidth < 360) {
                return Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    Align(
                      alignment: AlignmentDirectional.centerStart,
                      child: balanceChip,
                    ),
                    const SizedBox(height: 8),
                    statusDropdown,
                  ],
                );
              }
              return Row(
                children: [
                  balanceChip,
                  const SizedBox(width: 10),
                  Expanded(child: statusDropdown),
                ],
              );
            },
          ),
          const SizedBox(height: 12),
          Expanded(
            child: FutureBuilder<PagedResult<Supplier>>(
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
                if (items.isEmpty) {
                  return RefreshIndicator(
                    onRefresh: _refresh,
                    child: ListView(
                      physics: const AlwaysScrollableScrollPhysics(),
                      children: [
                        EmptyState(
                          action:
                              _page > 1
                                  ? TextButton(
                                    onPressed: () {
                                      _page = 1;
                                      _reload();
                                    },
                                    child: Text(
                                      tr(context, 'Try again', 'Thử lại'),
                                    ),
                                  )
                                  : null,
                          icon: Icons.local_shipping_outlined,
                          title: tr(
                            context,
                            'No suppliers',
                            'Chưa có nhà cung cấp',
                          ),
                          message: tr(
                            context,
                            'Add suppliers for purchasing and payables.',
                            'Thêm nhà cung cấp để quản lý nhập hàng và công nợ.',
                          ),
                        ),
                      ],
                    ),
                  );
                }
                return RefreshIndicator(
                  onRefresh: _refresh,
                  child: ListView.separated(
                    physics: const AlwaysScrollableScrollPhysics(),
                    itemCount: items.length + (result.totalPages > 1 ? 1 : 0),
                    separatorBuilder: (_, _) => const SizedBox(height: 8),
                    itemBuilder: (_, i) {
                      if (i == items.length) {
                        return CompactPager(
                          page: result.page,
                          totalPages: result.totalPages,
                          onChanged: (value) {
                            _page = value;
                            _reload();
                          },
                        );
                      }
                      final s = items[i];
                      return PaperCard(
                        onTap: () async {
                          await Navigator.push<void>(
                            context,
                            MaterialPageRoute(
                              builder:
                                  (_) => SupplierDetailScreen(supplierId: s.id),
                            ),
                          );
                          if (mounted) _reload();
                        },
                        child: Row(
                          children: [
                            CircleAvatar(
                              child: Text(
                                s.name.isEmpty ? '?' : s.name.characters.first,
                              ),
                            ),
                            const SizedBox(width: 12),
                            Expanded(
                              child: Column(
                                crossAxisAlignment: CrossAxisAlignment.start,
                                children: [
                                  Text(
                                    s.name,
                                    style: const TextStyle(
                                      fontWeight: FontWeight.w800,
                                    ),
                                  ),
                                  Text(
                                    '${s.purchaseCount} ${tr(context, 'purchases', 'phiếu nhập')}',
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
                                  money(s.outstandingBalance, s.currency),
                                  style: TextStyle(
                                    fontWeight: FontWeight.w800,
                                    color:
                                        s.outstandingBalance > 0
                                            ? Theme.of(
                                              context,
                                            ).colorScheme.tertiary
                                            : null,
                                  ),
                                ),
                                Text(
                                  tr(context, 'We owe', 'Còn nợ NCC'),
                                  style: Theme.of(context).textTheme.bodySmall,
                                ),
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

class SupplierDetailScreen extends StatefulWidget {
  const SupplierDetailScreen({super.key, required this.supplierId});
  final String supplierId;

  @override
  State<SupplierDetailScreen> createState() => _SupplierDetailScreenState();
}

class _SupplierDetailScreenState extends State<SupplierDetailScreen> {
  late Future<Json> _future;
  bool _ready = false;

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    if (!_ready) {
      _ready = true;
      _load();
    }
  }

  void _load() {
    _future = AppScope.of(context).repository.supplierDetail(widget.supplierId);
  }

  void _reload() => setState(_load);

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: Text(tr(context, 'Supplier', 'Nhà cung cấp')),
      actions: [
        if (AppScope.of(context).user?.canManage ?? false)
          FutureBuilder<Json>(
            future: _future,
            builder: (context, snapshot) {
              if (!snapshot.hasData) return const SizedBox.shrink();
              final raw = snapshot.data!['supplier'] ?? snapshot.data;
              final s = Supplier.fromJson(
                Map<String, dynamic>.from(raw as Map),
              );
              return IconButton(
                tooltip: tr(context, 'Edit supplier', 'Sửa nhà cung cấp'),
                icon: const Icon(Icons.edit_outlined),
                onPressed: () async {
                  final saved = await _showSupplierEditorSheet(context, s);
                  if (mounted && saved == true) _reload();
                },
              );
            },
          ),
      ],
    ),
    body: PagePadding(
      child: FutureBuilder<Json>(
        future: _future,
        builder: (context, snapshot) {
          if (snapshot.connectionState != ConnectionState.done) {
            return const Center(child: CircularProgressIndicator());
          }
          if (snapshot.hasError) {
            return ErrorState(error: snapshot.error!, onRetry: _reload);
          }
          final data = snapshot.data!;
          final rawSupplier = data['supplier'] ?? data;
          final supplier = Supplier.fromJson(
            Map<String, dynamic>.from(rawSupplier as Map),
          );
          final purchases =
              (data['purchases'] as List? ?? const [])
                  .whereType<Map>()
                  .map(
                    (item) =>
                        Purchase.fromJson(Map<String, dynamic>.from(item)),
                  )
                  .toList();
          final canManage = AppScope.of(context).user?.canManage ?? false;

          return RefreshIndicator(
            onRefresh: () async {
              _reload();
              await _future;
            },
            child: ListView(
              physics: const AlwaysScrollableScrollPhysics(),
              children: [
                PageIntro(
                  title: supplier.name,
                  subtitle: [
                    if (supplier.phone?.isNotEmpty ?? false) supplier.phone!,
                    if (supplier.email?.isNotEmpty ?? false) supplier.email!,
                  ].join(' · '),
                  action: StatusPill(supplier.status),
                ),
                const SizedBox(height: 12),
                PaperCard(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      Text(
                        tr(context, 'We owe', 'Cửa hàng còn nợ NCC'),
                        style: Theme.of(context).textTheme.bodySmall,
                      ),
                      const SizedBox(height: 4),
                      Text(
                        money(supplier.outstandingBalance, supplier.currency),
                        style: Theme.of(
                          context,
                        ).textTheme.headlineMedium?.copyWith(
                          fontWeight: FontWeight.w800,
                          color:
                              supplier.outstandingBalance > 0
                                  ? Theme.of(context).colorScheme.tertiary
                                  : null,
                        ),
                      ),
                      const Divider(height: 20),
                      Row(
                        children: [
                          Expanded(
                            child: Column(
                              crossAxisAlignment: CrossAxisAlignment.start,
                              children: [
                                Text(
                                  tr(
                                    context,
                                    'Total purchased',
                                    'Tổng đã nhập',
                                  ),
                                  style: Theme.of(context).textTheme.bodySmall,
                                ),
                                Text(
                                  money(
                                    supplier.totalPurchases,
                                    supplier.currency,
                                  ),
                                  style: const TextStyle(
                                    fontWeight: FontWeight.w700,
                                  ),
                                ),
                              ],
                            ),
                          ),
                          Expanded(
                            child: Column(
                              crossAxisAlignment: CrossAxisAlignment.end,
                              children: [
                                Text(
                                  tr(context, 'Paid', 'Đã trả'),
                                  style: Theme.of(context).textTheme.bodySmall,
                                ),
                                Text(
                                  money(supplier.totalPaid, supplier.currency),
                                  style: const TextStyle(
                                    fontWeight: FontWeight.w700,
                                  ),
                                ),
                              ],
                            ),
                          ),
                        ],
                      ),
                    ],
                  ),
                ),
                const SizedBox(height: 12),
                Wrap(
                  spacing: 8,
                  runSpacing: 8,
                  children: [
                    if (canManage &&
                        supplier.outstandingBalance > 0 &&
                        supplier.status != 'Archived')
                      FilledButton.icon(
                        onPressed: () async {
                          final ok = await _showSupplierPaymentSheet(
                            context,
                            supplier,
                          );
                          if (ok && context.mounted) {
                            showMessage(
                              context,
                              tr(
                                context,
                                'Supplier payment recorded',
                                'Đã ghi nhận thanh toán NCC',
                              ),
                            );
                            if (mounted) _reload();
                          }
                        },
                        icon: const Icon(Icons.payments_outlined),
                        label: Text(tr(context, 'Pay supplier', 'Trả nợ NCC')),
                      ),
                    if (canManage)
                      OutlinedButton.icon(
                        onPressed: () async {
                          final ok = await Navigator.push<bool>(
                            context,
                            MaterialPageRoute(
                              builder:
                                  (_) => PurchaseFormScreen(
                                    initialSupplierId: supplier.id,
                                  ),
                            ),
                          );
                          if (ok == true && mounted) _reload();
                        },
                        icon: const Icon(Icons.add_shopping_cart_outlined),
                        label: Text(tr(context, 'New purchase', 'Nhập hàng')),
                      ),
                    OutlinedButton.icon(
                      onPressed: () async {
                        await Navigator.push<void>(
                          context,
                          MaterialPageRoute(
                            builder:
                                (_) =>
                                    SupplierStatementScreen(supplier: supplier),
                          ),
                        );
                        if (mounted) _reload();
                      },
                      icon: const Icon(Icons.receipt_long_outlined),
                      label: Text(
                        tr(context, 'Supplier statement', 'Sao kê NCC'),
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 16),
                Text(
                  tr(context, 'Purchases', 'Phiếu nhập hàng'),
                  style: Theme.of(context).textTheme.titleMedium,
                ),
                const SizedBox(height: 8),
                if (purchases.isEmpty)
                  EmptyState(
                    icon: Icons.inventory_2_outlined,
                    title: tr(context, 'No purchases', 'Chưa có phiếu nhập'),
                    message: tr(
                      context,
                      'Purchases recorded for this supplier appear here.',
                      'Các phiếu nhập hàng từ nhà cung cấp này sẽ hiện ở đây.',
                    ),
                  )
                else
                  ...purchases.map(
                    (p) => Padding(
                      padding: const EdgeInsets.only(bottom: 8),
                      child: PaperCard(
                        onTap: () async {
                          await Navigator.push<void>(
                            context,
                            MaterialPageRoute(
                              builder:
                                  (_) => PurchaseDetailScreen(purchaseId: p.id),
                            ),
                          );
                          if (mounted) _reload();
                        },
                        child: Row(
                          children: [
                            Expanded(
                              child: Column(
                                crossAxisAlignment: CrossAxisAlignment.start,
                                children: [
                                  Text(
                                    p.purchaseNumber,
                                    style: const TextStyle(
                                      fontWeight: FontWeight.w800,
                                    ),
                                  ),
                                  Text(
                                    compactDate(p.purchasedAt),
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
                                  money(p.totalAmount, p.currency),
                                  style: const TextStyle(
                                    fontWeight: FontWeight.w800,
                                  ),
                                ),
                                StatusPill(
                                  p.status == 'Voided'
                                      ? 'Voided'
                                      : p.paymentStatus,
                                  positive: p.paymentStatus == 'Paid',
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
          );
        },
      ),
    ),
  );
}

class SupplierStatementScreen extends StatefulWidget {
  const SupplierStatementScreen({super.key, required this.supplier});
  final Supplier supplier;

  @override
  State<SupplierStatementScreen> createState() =>
      _SupplierStatementScreenState();
}

class _SupplierStatementScreenState extends State<SupplierStatementScreen> {
  late Future<Json> _future;
  bool _ready = false;
  DateTime? _from;
  DateTime? _to;

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    if (!_ready) {
      _ready = true;
      _load();
    }
  }

  void _load() {
    _future = AppScope.of(
      context,
    ).repository.supplierStatement(widget.supplier.id, from: _from, to: _to);
  }

  void _reload() => setState(_load);

  Future<void> _pickDate(bool isFrom) async {
    final now = DateTime.now();
    final picked = await showDatePicker(
      context: context,
      initialDate: (isFrom ? _from : _to) ?? now,
      firstDate: DateTime(2020),
      lastDate: DateTime(now.year + 2),
    );
    if (picked != null && mounted) {
      setState(() {
        if (isFrom) {
          _from = picked;
        } else {
          _to = picked;
        }
        _load();
      });
    }
  }

  Widget _summaryCard(
    BuildContext context,
    String label,
    double value,
    String currency, {
    bool highlight = false,
  }) => PaperCard(
    child: Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(label, style: Theme.of(context).textTheme.bodySmall),
        const SizedBox(height: 4),
        Text(
          money(value, currency),
          style: Theme.of(context).textTheme.titleMedium?.copyWith(
            fontWeight: FontWeight.w800,
            color: highlight ? Theme.of(context).colorScheme.tertiary : null,
          ),
        ),
      ],
    ),
  );

  @override
  Widget build(BuildContext context) {
    final currency = widget.supplier.currency;
    final canManage = AppScope.of(context).user?.canManage ?? false;
    return Scaffold(
      appBar: AppBar(
        title: Text(tr(context, 'Supplier statement', 'Sao kê NCC')),
      ),
      body: PagePadding(
        child: FutureBuilder<Json>(
          future: _future,
          builder: (context, snapshot) {
            if (snapshot.connectionState != ConnectionState.done) {
              return const Center(child: CircularProgressIndicator());
            }
            if (snapshot.hasError) {
              return ErrorState(error: snapshot.error!, onRetry: _reload);
            }
            final data = snapshot.data!;
            final totalDebits = jsonDouble(data['totalDebits']);
            final totalCredits = jsonDouble(data['totalCredits']);
            final closingBalance = jsonDouble(data['closingBalance']);
            final entries =
                (data['entries'] as List? ?? const [])
                    .whereType<Map>()
                    .map((item) => Map<String, dynamic>.from(item))
                    .toList();

            return ListView(
              children: [
                PageIntro(
                  title: widget.supplier.name,
                  subtitle: tr(
                    context,
                    'Supplier account statement',
                    'Sao kê công nợ nhà cung cấp',
                  ),
                ),
                const SizedBox(height: 10),
                Wrap(
                  spacing: 8,
                  runSpacing: 8,
                  children: [
                    OutlinedButton.icon(
                      onPressed: () => _pickDate(true),
                      icon: const Icon(Icons.calendar_today_outlined, size: 16),
                      label: Text(
                        _from != null
                            ? '${tr(context, 'From', 'Từ')}: ${compactDate(_from!)}'
                            : tr(context, 'From date', 'Từ ngày'),
                      ),
                    ),
                    OutlinedButton.icon(
                      onPressed: () => _pickDate(false),
                      icon: const Icon(Icons.calendar_today_outlined, size: 16),
                      label: Text(
                        _to != null
                            ? '${tr(context, 'To', 'Đến')}: ${compactDate(_to!)}'
                            : tr(context, 'To date', 'Đến ngày'),
                      ),
                    ),
                    if (_from != null || _to != null)
                      TextButton(
                        onPressed: () {
                          setState(() {
                            _from = null;
                            _to = null;
                            _load();
                          });
                        },
                        child: Text(tr(context, 'Clear', 'Xoá lọc')),
                      ),
                    if (canManage && closingBalance > 0)
                      FilledButton.icon(
                        onPressed: () async {
                          final ok = await _showSupplierPaymentSheet(
                            context,
                            widget.supplier,
                          );
                          if (ok && mounted) _reload();
                        },
                        icon: const Icon(Icons.payments_outlined, size: 18),
                        label: Text(tr(context, 'Pay supplier', 'Trả nợ NCC')),
                      ),
                  ],
                ),
                const SizedBox(height: 12),
                LayoutBuilder(
                  builder: (context, constraints) {
                    final cards = [
                      _summaryCard(
                        context,
                        tr(context, 'Total purchased', 'Tổng đã nhập'),
                        totalDebits,
                        currency,
                      ),
                      _summaryCard(
                        context,
                        tr(context, 'Paid', 'Đã trả'),
                        totalCredits,
                        currency,
                      ),
                      _summaryCard(
                        context,
                        tr(context, 'We owe', 'Còn nợ NCC'),
                        closingBalance,
                        currency,
                        highlight: closingBalance > 0,
                      ),
                    ];
                    if (constraints.maxWidth < 460) {
                      return Column(
                        crossAxisAlignment: CrossAxisAlignment.stretch,
                        children: [
                          for (int i = 0; i < cards.length; i++) ...[
                            if (i > 0) const SizedBox(height: 8),
                            cards[i],
                          ],
                        ],
                      );
                    }
                    return Row(
                      children: [
                        for (int i = 0; i < cards.length; i++) ...[
                          if (i > 0) const SizedBox(width: 8),
                          Expanded(child: cards[i]),
                        ],
                      ],
                    );
                  },
                ),
                const SizedBox(height: 14),
                if (entries.isEmpty)
                  EmptyState(
                    icon: Icons.receipt_long_outlined,
                    title: tr(context, 'No transactions', 'Chưa có giao dịch'),
                    message: tr(
                      context,
                      'Purchases and payments will appear here.',
                      'Các phiếu nhập và thanh toán sẽ hiện ở đây.',
                    ),
                  )
                else
                  ...entries.map((entry) {
                    final debit = jsonDouble(entry['debit']);
                    final credit = jsonDouble(entry['credit']);
                    final balance = jsonDouble(entry['runningBalance']);
                    final date =
                        DateTime.tryParse(entry['date']?.toString() ?? '') ??
                        DateTime.now();
                    return Padding(
                      padding: const EdgeInsets.only(bottom: 8),
                      child: PaperCard(
                        child: Row(
                          children: [
                            Expanded(
                              child: Column(
                                crossAxisAlignment: CrossAxisAlignment.start,
                                children: [
                                  Text(
                                    entry['reference']?.toString() ?? '',
                                    style: const TextStyle(
                                      fontWeight: FontWeight.w700,
                                    ),
                                  ),
                                  Text(
                                    compactDate(date),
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
                                  debit > 0
                                      ? '+${money(debit, currency)}'
                                      : '-${money(credit, currency)}',
                                  style: const TextStyle(
                                    fontWeight: FontWeight.w800,
                                  ),
                                ),
                                Text(
                                  '${tr(context, 'Balance', 'Số dư')}: ${money(balance, currency)}',
                                  style: Theme.of(context).textTheme.bodySmall,
                                ),
                              ],
                            ),
                          ],
                        ),
                      ),
                    );
                  }),
              ],
            );
          },
        ),
      ),
    );
  }
}
