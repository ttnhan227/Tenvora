import 'package:flutter/material.dart';

import '../../core/utils/formatters.dart';
import '../../domain/models.dart';
import '../../state/app_controller.dart';
import '../../data/tenvora_repository.dart';
import 'customers_screen.dart';
import 'products_screen.dart';
import 'receipt_preview_sheet.dart';
import '../widgets/common.dart';
import '../widgets/action_guard.dart';
import '../widgets/search_controller.dart';

class SalesScreen extends StatefulWidget {
  const SalesScreen({super.key, this.embedded = false});
  final bool embedded;
  @override
  State<SalesScreen> createState() => _SalesScreenState();
}

class _SalesScreenState extends State<SalesScreen> {
  late final _search = DebouncedSearchController(() {
    if (!mounted) return;
    _page = 1;
    _reload();
  });
  late Future<PagedResult<Sale>> _future;
  bool _ready = false;
  int _page = 1;
  @override
  void dispose() {
    _observedRepository?.changes.removeListener(_recordsChanged);
    _search.dispose();
    super.dispose();
  }

  TenvoraRepository? _observedRepository;
  void _recordsChanged() {
    if (mounted) setState(_load);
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
    _future = AppScope.of(
      context,
    ).repository.sales(search: _search.text, page: _page);
  }

  void _reload() => setState(_load);
  Future<void> _create() async {
    Sale? createdSale;
    if (await Navigator.push<bool>(
          context,
          MaterialPageRoute(
            builder:
                (_) =>
                    SaleFormScreen(onSaleSaved: (sale) => createdSale = sale),
          ),
        ) ==
        true) {
      _reload();
      if (mounted && createdSale != null) {
        final saved = createdSale!;
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text(
              tr(
                context,
                'Sale recorded: ${saved.saleNumber}',
                'Đã lưu đơn ${saved.saleNumber}',
              ),
            ),
            action: SnackBarAction(
              label: tr(context, 'Receipt', 'Xem phiếu'),
              onPressed: () {
                if (mounted) {
                  showReceiptPreviewSheet(context, sale: saved);
                }
              },
            ),
          ),
        );
      }
    }
  }

  Future<void> _detail(Sale sale) async {
    await Navigator.push(
      context,
      MaterialPageRoute(builder: (_) => SaleDetailScreen(saleId: sale.id)),
    );
    _reload();
  }

  @override
  Widget build(BuildContext context) {
    final content = PagePadding(
      child: Column(
        children: [
          if (widget.embedded)
            PageIntro(
              title: tr(context, 'Sales ledger', 'Sổ bán hàng'),
              subtitle: tr(
                context,
                'Invoices, payments and balances',
                'Hóa đơn, thanh toán và công nợ',
              ),
            ),
          if (widget.embedded) const SizedBox(height: 14),
          TextField(
            controller: _search,
            onSubmitted: (_) => _search.searchNow(),
            decoration: InputDecoration(
              hintText: tr(
                context,
                'Search sale or customer',
                'Tìm giao dịch hoặc khách',
              ),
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
          const SizedBox(height: 12),
          Expanded(
            child: FutureBuilder<PagedResult<Sale>>(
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
                  final isSearching = _search.text.trim().isNotEmpty;
                  return EmptyState(
                    icon:
                        isSearching
                            ? Icons.search_off_outlined
                            : Icons.receipt_long_outlined,
                    title:
                        isSearching
                            ? tr(
                              context,
                              'No matching sales found',
                              'Không tìm thấy đơn bán phù hợp',
                            )
                            : tr(context, 'No sales yet', 'Chưa có giao dịch'),
                    message:
                        isSearching
                            ? tr(
                              context,
                              'Try a different keyword or clear the search filter.',
                              'Thử từ khóa khác hoặc xóa bộ lọc tìm kiếm.',
                            )
                            : tr(
                              context,
                              'Create a sale to start your ledger.',
                              'Tạo giao dịch để bắt đầu sổ bán hàng.',
                            ),
                    action:
                        isSearching
                            ? TextButton(
                              onPressed: () {
                                _search.clear();
                                _page = 1;
                                _reload();
                              },
                              child: Text(
                                tr(context, 'Clear search', 'Xóa tìm kiếm'),
                              ),
                            )
                            : _page > 1
                            ? TextButton(
                              onPressed: () {
                                _page = 1;
                                _reload();
                              },
                              child: Text(tr(context, 'Try again', 'Thử lại')),
                            )
                            : AppScope.of(context).user!.canManage
                            ? FilledButton.icon(
                              onPressed: _create,
                              icon: const Icon(Icons.add),
                              label: Text(tr(context, 'New sale', 'Tạo đơn')),
                            )
                            : null,
                  );
                }
                return RefreshIndicator(
                  onRefresh: () async {
                    _reload();
                    await _future;
                  },
                  child: ListView.separated(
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
                        onTap: () => _detail(s),
                        child: Column(
                          children: [
                            Row(
                              children: [
                                Expanded(
                                  child: Text(
                                    s.customerName,
                                    style: const TextStyle(
                                      fontWeight: FontWeight.w800,
                                    ),
                                  ),
                                ),
                                StatusPill(s.status),
                              ],
                            ),
                            const SizedBox(height: 5),
                            Row(
                              children: [
                                Expanded(
                                  child: Text(
                                    '${s.saleNumber} · ${compactDate(s.soldAt)}',
                                    style:
                                        Theme.of(context).textTheme.bodySmall,
                                  ),
                                ),
                                Text(
                                  money(s.totalAmount, s.currency),
                                  style: const TextStyle(
                                    fontWeight: FontWeight.w800,
                                  ),
                                ),
                              ],
                            ),
                            const SizedBox(height: 8),
                            Row(
                              children: [
                                StatusPill(
                                  s.paymentStatus,
                                  positive: s.paymentStatus == 'Paid',
                                ),
                                const Spacer(),
                                Text(
                                  s.outstandingBalance > 0
                                      ? '${tr(context, 'Due', 'Còn nợ')}: ${money(s.outstandingBalance, s.currency)}'
                                      : tr(context, 'Settled', 'Đã thanh toán'),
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
    );
    if (widget.embedded) {
      return Stack(
        children: [
          content,
          if (AppScope.of(context).user!.canManage)
            Positioned(
              right: 16,
              bottom: 16,
              child: FloatingActionButton.extended(
                heroTag: 'saleFab',
                onPressed: _create,
                icon: const Icon(Icons.add),
                label: Text(tr(context, 'New sale', 'Tạo đơn')),
              ),
            ),
        ],
      );
    }
    return Scaffold(
      appBar: AppBar(title: Text(tr(context, 'Sales', 'Bán hàng'))),
      floatingActionButton:
          AppScope.of(context).user!.canManage
              ? FloatingActionButton.extended(
                onPressed: _create,
                icon: const Icon(Icons.add),
                label: Text(tr(context, 'New sale', 'Tạo đơn')),
              )
              : null,
      body: content,
    );
  }
}

class _DraftLine {
  _DraftLine(this.product, {this.quantity = 1, double? unitPrice})
    : unitPrice = unitPrice ?? product.defaultPrice;
  final Product product;
  double quantity;
  double unitPrice;
  double get total => unitPrice * quantity;
}

enum _SalePaymentMode { paid, partial, unpaid }

class SaleFormScreen extends StatefulWidget {
  const SaleFormScreen({super.key, this.correctingSale, this.onSaleSaved});
  final Sale? correctingSale;
  final ValueChanged<Sale>? onSaleSaved;
  @override
  State<SaleFormScreen> createState() => _SaleFormScreenState();
}

class _SaleFormScreenState extends State<SaleFormScreen> with ActionGuard {
  Customer? _customer;
  late bool _isWalkIn = widget.correctingSale == null;
  List<Customer> _customers = [];
  List<Product> _products = [];
  final List<_DraftLine> _lines = [];
  final _payment = TextEditingController(text: '');
  final _discount = TextEditingController(text: '');
  final _notes = TextEditingController();
  final _scroll = ScrollController();
  DateTime? _dueDate;
  _SalePaymentMode _paymentMode = _SalePaymentMode.paid;
  String _method = 'Cash';
  bool _loading = true;
  bool _bootstrapping = false;
  Object? _loadError;
  bool _busy = false;
  double get subtotal => _lines.fold(0, (sum, line) => sum + line.total);
  double get discountAmount {
    final currency = AppScope.of(context).user?.preferredCurrency ?? 'VND';
    final raw = numberOf(_discount.text, currency: currency);
    return raw.clamp(0, subtotal).toDouble();
  }

  double get total => (subtotal - discountAmount).clamp(0, double.infinity);
  bool get _walkInActive => _isWalkIn || (_customer?.isWalkIn ?? false);

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    if (_loading) _bootstrap();
  }

  @override
  void dispose() {
    _payment.dispose();
    _discount.dispose();
    _notes.dispose();
    _scroll.dispose();
    super.dispose();
  }

  Future<void> _bootstrap() async {
    if (_bootstrapping || !mounted) return;
    _bootstrapping = true;
    setState(() {
      _loading = true;
      _loadError = null;
    });
    try {
      final repo = AppScope.of(context).repository;
      final values = await Future.wait([
        repo.allCustomers(),
        repo.allProducts(),
      ]);
      if (mounted) {
        setState(() {
          _customers = values[0] as List<Customer>;
          _products = values[1] as List<Product>;
          final editing = widget.correctingSale;
          if (editing != null) {
            final matchedCustomer = _customers.where(
              (c) => c.id == editing.customerId,
            );
            _customer =
                matchedCustomer.isNotEmpty
                    ? matchedCustomer.first
                    : (_customers.isEmpty ? null : _customers.first);
            _isWalkIn = _customer?.isWalkIn ?? false;
            _lines.clear();
            for (final item in editing.items) {
              final matched = _products.where((p) => p.id == item.productId);
              final product =
                  matched.isNotEmpty
                      ? matched.first
                      : Product(
                        id: item.productId,
                        name: item.productName,
                        sku: null,
                        unit: item.unit,
                        defaultPrice: item.unitPrice,
                        costPrice: 0,
                        stockQuantity: 0,
                        minStockLevel: null,
                        currency: editing.currency,
                        isActive: true,
                        trackInventory: true,
                        notes: null,
                        imageDataUrl: null,
                      );
              _lines.add(
                _DraftLine(
                  product,
                  quantity: item.quantity,
                  unitPrice: item.unitPrice,
                ),
              );
            }
            if (editing.paidAmount >= editing.totalAmount) {
              _paymentMode = _SalePaymentMode.paid;
              _payment.text = '';
            } else if (editing.paidAmount <= 0) {
              _paymentMode = _SalePaymentMode.unpaid;
              _payment.text = '';
            } else {
              _paymentMode = _SalePaymentMode.partial;
              _payment.text = editableMoneyText(
                editing.paidAmount,
                editing.currency,
              );
            }
            final activePay = editing.payments.where((p) => !p.isReversed);
            if (activePay.isNotEmpty) {
              _method = activePay.first.method;
            }
            if (editing.discountAmount > 0) {
              _discount.text = editableMoneyText(
                editing.discountAmount,
                editing.currency,
              );
            }
            _dueDate = editing.dueDate;
            _notes.text = editing.notes ?? '';
          } else if (!_isWalkIn) {
            if (_customer == null && _customers.isNotEmpty) {
              _customer = _customers.first;
            }
            if (_customer != null && _customer!.isWalkIn) {
              _paymentMode = _SalePaymentMode.paid;
            }
          }
          _loading = false;
        });
      }
    } catch (e) {
      if (mounted) {
        setState(() {
          _loading = false;
          _loadError = e;
        });
      }
    } finally {
      _bootstrapping = false;
    }
  }

  Future<void> _pickCustomer() async {
    var query = '';
    final picked = await showModalBottomSheet<Customer?>(
      context: context,
      isScrollControlled: true,
      builder: (c) {
        return StatefulBuilder(
          builder: (c, setLocal) {
            final q = query.trim().toLowerCase();
            final filtered =
                _customers.where((item) {
                  if (q.isEmpty) return true;
                  return item.name.toLowerCase().contains(q) ||
                      (item.phone?.toLowerCase().contains(q) ?? false);
                }).toList();
            return SafeArea(
              child: Padding(
                padding: EdgeInsets.fromLTRB(
                  16,
                  16,
                  16,
                  MediaQuery.viewInsetsOf(c).bottom + 16,
                ),
                child: SizedBox(
                  height: MediaQuery.sizeOf(c).height * 0.65,
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      TextField(
                        autofocus: true,
                        onChanged: (v) => setLocal(() => query = v),
                        decoration: InputDecoration(
                          prefixIcon: const Icon(Icons.search),
                          hintText: tr(
                            context,
                            'Search customer…',
                            'Tìm khách hàng…',
                          ),
                        ),
                      ),
                      const SizedBox(height: 12),
                      Expanded(
                        child: ListView.builder(
                          itemCount: filtered.length,
                          itemBuilder: (_, idx) {
                            final item = filtered[idx];
                            return ListTile(
                              title: Text(item.name),
                              subtitle:
                                  item.outstandingBalance > 0
                                      ? Text(
                                        '${tr(context, 'Due', 'Còn nợ')}: ${money(item.outstandingBalance, item.currency)}',
                                      )
                                      : (item.phone != null
                                          ? Text(item.phone!)
                                          : null),
                              onTap: () => Navigator.pop(c, item),
                            );
                          },
                        ),
                      ),
                    ],
                  ),
                ),
              ),
            );
          },
        );
      },
    );
    if (picked != null && mounted) {
      setState(() {
        _customer = picked;
        _isWalkIn = picked.isWalkIn;
        if (_walkInActive) _paymentMode = _SalePaymentMode.paid;
      });
    }
  }

  Future<void> _addLine() async {
    var query = '';
    final picked = await showModalBottomSheet<Product?>(
      context: context,
      isScrollControlled: true,
      builder: (c) {
        return StatefulBuilder(
          builder: (c, setLocal) {
            final q = query.trim().toLowerCase();
            final filtered =
                _products.where((item) {
                  if (q.isEmpty) return true;
                  return item.name.toLowerCase().contains(q) ||
                      (item.sku?.toLowerCase().contains(q) ?? false);
                }).toList();
            return SafeArea(
              child: Padding(
                padding: EdgeInsets.fromLTRB(
                  16,
                  16,
                  16,
                  MediaQuery.viewInsetsOf(c).bottom + 16,
                ),
                child: SizedBox(
                  height: MediaQuery.sizeOf(c).height * 0.65,
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      TextField(
                        autofocus: true,
                        onChanged: (v) => setLocal(() => query = v),
                        decoration: InputDecoration(
                          prefixIcon: const Icon(Icons.search),
                          hintText: tr(
                            context,
                            'Search product…',
                            'Tìm sản phẩm…',
                          ),
                        ),
                      ),
                      const SizedBox(height: 12),
                      Expanded(
                        child: ListView.builder(
                          itemCount: filtered.length,
                          itemBuilder: (_, idx) {
                            final item = filtered[idx];
                            final stockText =
                                item.trackInventory
                                    ? '${tr(context, 'Stock', 'Tồn')}: ${stockQuantity(item.stockQuantity)} ${item.unit}'
                                    : item.unit;
                            return ListTile(
                              title: Text(item.name),
                              subtitle: Text(
                                '$stockText · ${money(item.defaultPrice, item.currency)}',
                              ),
                              onTap: () => Navigator.pop(c, item),
                            );
                          },
                        ),
                      ),
                    ],
                  ),
                ),
              ),
            );
          },
        );
      },
    );
    if (picked == null || !mounted) return;
    setState(() {
      final existingIdx = _lines.indexWhere((l) => l.product.id == picked.id);
      if (existingIdx >= 0) {
        _lines[existingIdx].quantity = _lines[existingIdx].quantity + 1;
      } else {
        _lines.add(_DraftLine(picked));
      }
    });
  }

  Future<void> _editLine(int index) async {
    final line = _lines[index];
    var qtyText = editableNumberText(line.quantity);
    var priceText = editableMoneyText(line.unitPrice, line.product.currency);
    final ok = await showDialog<bool>(
      context: context,
      builder:
          (c) => AlertDialog(
            scrollable: true,
            title: Text(line.product.name),
            content: Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                TextFormField(
                  initialValue: qtyText,
                  onChanged: (v) => qtyText = v,
                  keyboardType: const TextInputType.numberWithOptions(
                    decimal: true,
                  ),
                  decoration: InputDecoration(
                    labelText: tr(context, 'Quantity', 'Số lượng'),
                  ),
                ),
                const SizedBox(height: 10),
                TextFormField(
                  initialValue: priceText,
                  onChanged: (v) => priceText = v,
                  keyboardType: const TextInputType.numberWithOptions(
                    decimal: true,
                  ),
                  inputFormatters: [
                    CurrencyInputFormatter(currency: line.product.currency),
                  ],
                  decoration: InputDecoration(
                    labelText: tr(context, 'Unit price', 'Đơn giá'),
                  ),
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
                child: Text(tr(context, 'Save', 'Lưu')),
              ),
            ],
          ),
    );
    if (ok == true && mounted) {
      final parsedQty = numberOf(qtyText);
      final parsedPrice = numberOf(priceText, currency: line.product.currency);
      setState(() {
        line.quantity = parsedQty > 0 ? parsedQty : 1;
        line.unitPrice = parsedPrice >= 0 ? parsedPrice : line.unitPrice;
      });
    }
  }

  Future<void> _submit() => runAction(_submitAction);

  Future<void> _submitAction() async {
    if ((!_isWalkIn && _customer == null) || _lines.isEmpty) {
      showMessage(
        context,
        tr(
          context,
          'Choose a customer and at least one product.',
          'Chọn khách hàng và ít nhất một sản phẩm.',
        ),
        error: true,
      );
      return;
    }
    final currency = AppScope.of(context).user?.preferredCurrency ?? 'VND';
    final effectivePayment = switch (_paymentMode) {
      _SalePaymentMode.paid => total,
      _SalePaymentMode.unpaid => 0.0,
      _SalePaymentMode.partial =>
        numberOf(_payment.text, currency: currency).clamp(0, total).toDouble(),
    };
    if (_walkInActive && effectivePayment < total) {
      showMessage(
        context,
        tr(
          context,
          'Walk-in sales must be paid in full.',
          'Đơn khách lẻ cần thanh toán đủ.',
        ),
        error: true,
      );
      return;
    }
    setState(() => _busy = true);
    try {
      final payload = {
        if (!_isWalkIn && _customer != null) 'customerId': _customer!.id,
        'isWalkIn': _walkInActive,
        'items':
            _lines
                .map(
                  (l) => {
                    'productId': l.product.id,
                    'quantity': l.quantity,
                    'unitPrice': l.unitPrice,
                  },
                )
                .toList(),
        if (discountAmount > 0) 'discountAmount': discountAmount,
        if (_dueDate != null)
          'dueDate':
              DateTime.utc(
                _dueDate!.year,
                _dueDate!.month,
                _dueDate!.day,
                23,
                59,
                59,
              ).toIso8601String(),
        'paymentAmount': effectivePayment,
        'paymentMethod': _method,
        'notes': _notes.text.trim(),
      };
      final repo = AppScope.of(context).repository;
      final savedSale =
          widget.correctingSale != null
              ? await repo.correctSale(widget.correctingSale!.id, payload)
              : await repo.createSale(payload);
      widget.onSaleSaved?.call(savedSale);
      if (mounted) Navigator.pop(context, true);
    } catch (e) {
      if (mounted) showMessage(context, readableError(e), error: true);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final currency = AppScope.of(context).user?.preferredCurrency ?? 'VND';
    return guardActions(
      Scaffold(
        appBar: AppBar(
          title: Text(
            widget.correctingSale != null
                ? '${tr(context, 'Edit / Correct', 'Sửa đơn')} · ${widget.correctingSale!.saleNumber}'
                : tr(context, 'New sale', 'Tạo đơn bán'),
          ),
        ),
        body:
            _loading
                ? const Center(child: CircularProgressIndicator())
                : _loadError != null
                ? ErrorState(error: _loadError!, onRetry: _bootstrap)
                : PagePadding(
                  child: ListView(
                    controller: _scroll,
                    children: [
                      if (widget.correctingSale != null) ...[
                        PaperCard(
                          child: Text(
                            tr(
                              context,
                              'The original order will be marked Replaced in audit history and replaced atomically.',
                              'Đơn cũ sẽ được lưu ở trạng thái Đã thay thế trong lịch sử kiểm toán và thay thế nguyên tử.',
                            ),
                            style: Theme.of(context).textTheme.bodySmall,
                          ),
                        ),
                        const SizedBox(height: 12),
                      ],
                      PageIntro(
                        title: tr(context, 'Build the sale', 'Tạo đơn hàng'),
                        subtitle: tr(
                          context,
                          'Select a customer, products and payment.',
                          'Chọn khách, sản phẩm và thanh toán.',
                        ),
                      ),
                      const SizedBox(height: 18),
                      Wrap(
                        spacing: 8,
                        runSpacing: 8,
                        children: [
                          FilterChip(
                            selected: _walkInActive,
                            avatar: const Icon(Icons.flash_on, size: 18),
                            label: Text(
                              tr(context, 'Walk-in guest', 'Khách lẻ'),
                            ),
                            onSelected: (selected) {
                              setState(() {
                                _isWalkIn = selected;
                                if (selected) {
                                  _customer = null;
                                  _paymentMode = _SalePaymentMode.paid;
                                } else if (_customers.isNotEmpty) {
                                  _customer = _customers.first;
                                }
                              });
                            },
                          ),
                          if (_customers.isNotEmpty)
                            OutlinedButton.icon(
                              onPressed: _pickCustomer,
                              icon: const Icon(Icons.person_search_outlined),
                              label: Text(
                                _walkInActive
                                    ? tr(context, 'Customer', 'Khách hàng')
                                    : (_customer?.name ??
                                        tr(context, 'Customer', 'Khách hàng')),
                              ),
                            ),
                        ],
                      ),
                      const SizedBox(height: 10),
                      if (_customers.isEmpty && !_isWalkIn)
                        EmptyState(
                          icon: Icons.person_add_alt_1,
                          title: tr(context, 'Customers', 'Khách hàng'),
                          message: '',
                          action: FilledButton(
                            onPressed: () async {
                              await Navigator.push(
                                context,
                                MaterialPageRoute(
                                  builder: (_) => const CustomersScreen(),
                                ),
                              );
                              if (mounted) {
                                await _bootstrap();
                                if (_scroll.hasClients) _scroll.jumpTo(0);
                              }
                            },
                            child: Text(tr(context, 'Customers', 'Khách hàng')),
                          ),
                        ),
                      if (_products.isEmpty)
                        OutlinedButton.icon(
                          onPressed: () async {
                            await Navigator.push(
                              context,
                              MaterialPageRoute(
                                builder: (_) => const ProductsScreen(),
                              ),
                            );
                            if (mounted) await _bootstrap();
                          },
                          icon: const Icon(Icons.add),
                          label: Text(
                            tr(context, 'Products & stock', 'Sản phẩm & kho'),
                          ),
                        ),
                      const SizedBox(height: 18),
                      Row(
                        children: [
                          Expanded(
                            child: Text(
                              tr(context, 'Line items', 'Sản phẩm'),
                              style: Theme.of(context).textTheme.titleLarge,
                            ),
                          ),
                          OutlinedButton.icon(
                            onPressed: _products.isEmpty ? null : _addLine,
                            icon: const Icon(Icons.add),
                            label: Text(tr(context, 'Add', 'Thêm')),
                          ),
                        ],
                      ),
                      const SizedBox(height: 8),
                      if (_lines.isEmpty)
                        PaperCard(
                          child: Text(
                            tr(
                              context,
                              'No products added.',
                              'Chưa thêm sản phẩm.',
                            ),
                            textAlign: TextAlign.center,
                          ),
                        )
                      else
                        ..._lines.asMap().entries.map((entry) {
                          final l = entry.value;
                          return Padding(
                            padding: const EdgeInsets.only(bottom: 8),
                            child: PaperCard(
                              child: Column(
                                crossAxisAlignment: CrossAxisAlignment.stretch,
                                children: [
                                  Row(
                                    children: [
                                      Expanded(
                                        child: InkWell(
                                          onTap: () => _editLine(entry.key),
                                          child: Column(
                                            crossAxisAlignment:
                                                CrossAxisAlignment.start,
                                            children: [
                                              Text(
                                                l.product.name,
                                                style: const TextStyle(
                                                  fontWeight: FontWeight.w700,
                                                ),
                                              ),
                                              Text(
                                                '${stockQuantity(l.quantity)} ${l.product.unit} × ${money(l.unitPrice, l.product.currency)}',
                                                style:
                                                    Theme.of(
                                                      context,
                                                    ).textTheme.bodySmall,
                                              ),
                                            ],
                                          ),
                                        ),
                                      ),
                                      Text(
                                        money(l.total, l.product.currency),
                                        style: const TextStyle(
                                          fontWeight: FontWeight.w800,
                                        ),
                                      ),
                                      IconButton(
                                        tooltip: tr(
                                          context,
                                          'Remove sale item',
                                          'Xóa mặt hàng bán',
                                        ),
                                        onPressed:
                                            () => setState(
                                              () => _lines.removeAt(entry.key),
                                            ),
                                        icon: const Icon(Icons.close),
                                      ),
                                    ],
                                  ),
                                  const SizedBox(height: 6),
                                  Wrap(
                                    spacing: 6,
                                    runSpacing: 6,
                                    crossAxisAlignment:
                                        WrapCrossAlignment.center,
                                    children: [
                                      IconButton.outlined(
                                        tooltip: tr(
                                          context,
                                          'Decrease quantity',
                                          'Giảm số lượng',
                                        ),
                                        onPressed: () {
                                          setState(() {
                                            if (l.quantity > 1) {
                                              l.quantity -= 1;
                                            } else {
                                              _lines.removeAt(entry.key);
                                            }
                                          });
                                        },
                                        icon: const Icon(Icons.remove),
                                      ),
                                      Text(
                                        stockQuantity(l.quantity),
                                        style: const TextStyle(
                                          fontWeight: FontWeight.w700,
                                        ),
                                      ),
                                      IconButton.outlined(
                                        tooltip: tr(
                                          context,
                                          'Increase quantity',
                                          'Tăng số lượng',
                                        ),
                                        onPressed:
                                            () =>
                                                setState(() => l.quantity += 1),
                                        icon: const Icon(Icons.add),
                                      ),
                                      TextButton.icon(
                                        onPressed: () => _editLine(entry.key),
                                        icon: const Icon(
                                          Icons.edit_outlined,
                                          size: 16,
                                        ),
                                        label: Text(
                                          tr(
                                            context,
                                            'Edit line',
                                            'Sửa giá / SL',
                                          ),
                                        ),
                                      ),
                                    ],
                                  ),
                                ],
                              ),
                            ),
                          );
                        }),
                      const SizedBox(height: 10),
                      Row(
                        children: [
                          Expanded(
                            child: TextField(
                              controller: _discount,
                              onChanged: (_) => setState(() {}),
                              keyboardType:
                                  const TextInputType.numberWithOptions(
                                    decimal: true,
                                  ),
                              inputFormatters: [
                                CurrencyInputFormatter(currency: currency),
                              ],
                              decoration: InputDecoration(
                                labelText: tr(context, 'Discount', 'Giảm giá'),
                              ),
                            ),
                          ),
                          const SizedBox(width: 10),
                          Expanded(
                            child: OutlinedButton.icon(
                              onPressed: () async {
                                final now = DateTime.now();
                                final picked = await showDatePicker(
                                  context: context,
                                  initialDate:
                                      _dueDate ??
                                      now.add(const Duration(days: 7)),
                                  firstDate: DateTime(2020),
                                  lastDate: DateTime(2100),
                                );
                                if (picked != null && mounted) {
                                  setState(() => _dueDate = picked);
                                }
                              },
                              icon: const Icon(Icons.event_outlined, size: 18),
                              label: Text(
                                _dueDate != null
                                    ? compactDate(_dueDate!)
                                    : tr(context, 'Due date', 'Hạn thanh toán'),
                                overflow: TextOverflow.ellipsis,
                              ),
                            ),
                          ),
                        ],
                      ),
                      const SizedBox(height: 10),
                      PaperCard(
                        child: Column(
                          children: [
                            if (discountAmount > 0) ...[
                              Row(
                                children: [
                                  Expanded(
                                    child: Text(
                                      tr(context, 'Subtotal', 'Tạm tính'),
                                      style:
                                          Theme.of(context).textTheme.bodySmall,
                                    ),
                                  ),
                                  Text(
                                    money(subtotal, currency),
                                    style:
                                        Theme.of(context).textTheme.bodySmall,
                                  ),
                                ],
                              ),
                              const SizedBox(height: 4),
                              Row(
                                children: [
                                  Expanded(
                                    child: Text(
                                      tr(context, 'Discount', 'Giảm giá'),
                                      style:
                                          Theme.of(context).textTheme.bodySmall,
                                    ),
                                  ),
                                  Text(
                                    '-${money(discountAmount, currency)}',
                                    style:
                                        Theme.of(context).textTheme.bodySmall,
                                  ),
                                ],
                              ),
                              const Divider(),
                            ],
                            Row(
                              children: [
                                Expanded(
                                  child: Text(
                                    tr(context, 'Total', 'Tổng cộng'),
                                    style:
                                        Theme.of(context).textTheme.titleLarge,
                                  ),
                                ),
                                const SizedBox(width: 8),
                                Flexible(
                                  child: FittedBox(
                                    fit: BoxFit.scaleDown,
                                    alignment: Alignment.centerRight,
                                    child: Text(
                                      money(total, currency),
                                      style:
                                          Theme.of(
                                            context,
                                          ).textTheme.titleLarge,
                                    ),
                                  ),
                                ),
                              ],
                            ),
                          ],
                        ),
                      ),
                      const SizedBox(height: 16),
                      Wrap(
                        spacing: 8,
                        runSpacing: 8,
                        children: [
                          ChoiceChip(
                            label: Text(tr(context, 'Paid in full', 'Trả đủ')),
                            selected: _paymentMode == _SalePaymentMode.paid,
                            onSelected:
                                (_) => setState(
                                  () => _paymentMode = _SalePaymentMode.paid,
                                ),
                          ),
                          ChoiceChip(
                            label: Text(
                              tr(context, 'Partly paid', 'Trả một phần'),
                            ),
                            selected: _paymentMode == _SalePaymentMode.partial,
                            onSelected:
                                _walkInActive
                                    ? null
                                    : (_) => setState(
                                      () =>
                                          _paymentMode =
                                              _SalePaymentMode.partial,
                                    ),
                          ),
                          ChoiceChip(
                            label: Text(tr(context, 'On credit', 'Ghi nợ')),
                            selected: _paymentMode == _SalePaymentMode.unpaid,
                            onSelected:
                                _walkInActive
                                    ? null
                                    : (_) => setState(
                                      () =>
                                          _paymentMode =
                                              _SalePaymentMode.unpaid,
                                    ),
                          ),
                        ],
                      ),
                      if (_walkInActive) ...[
                        const SizedBox(height: 6),
                        Text(
                          tr(
                            context,
                            'Walk-in sales must be paid in full.',
                            'Đơn khách lẻ cần thanh toán đủ.',
                          ),
                          style: Theme.of(context).textTheme.bodySmall,
                        ),
                      ],
                      if (_paymentMode != _SalePaymentMode.unpaid) ...[
                        const SizedBox(height: 12),
                        Row(
                          children: [
                            if (_paymentMode == _SalePaymentMode.partial) ...[
                              Expanded(
                                child: TextField(
                                  controller: _payment,
                                  keyboardType:
                                      const TextInputType.numberWithOptions(
                                        decimal: true,
                                      ),
                                  inputFormatters: [
                                    CurrencyInputFormatter(currency: currency),
                                  ],
                                  decoration: InputDecoration(
                                    labelText: tr(
                                      context,
                                      'Paid now',
                                      'Thanh toán ngay',
                                    ),
                                  ),
                                ),
                              ),
                              const SizedBox(width: 10),
                            ],
                            Expanded(
                              child: DropdownButtonFormField<String>(
                                isExpanded: true,
                                initialValue: _method,
                                decoration: InputDecoration(
                                  labelText: tr(
                                    context,
                                    'Method',
                                    'Phương thức',
                                  ),
                                ),
                                items:
                                    const [
                                          'Cash',
                                          'Bank transfer',
                                          'Card',
                                          'Other',
                                        ]
                                        .map(
                                          (v) => DropdownMenuItem(
                                            value: v,
                                            child: Text(
                                              tr(context, v, v),
                                              overflow: TextOverflow.ellipsis,
                                            ),
                                          ),
                                        )
                                        .toList(),
                                onChanged: (v) => _method = v!,
                              ),
                            ),
                          ],
                        ),
                      ],
                      const SizedBox(height: 12),
                      TextField(
                        controller: _notes,
                        maxLines: 2,
                        decoration: InputDecoration(
                          labelText: tr(context, 'Notes', 'Ghi chú'),
                        ),
                      ),
                      const SizedBox(height: 20),
                      FilledButton.icon(
                        onPressed: _busy ? null : _submit,
                        icon: const Icon(Icons.check),
                        label: Text(
                          tr(context, 'Post sale', 'Ghi nhận bán hàng'),
                        ),
                      ),
                    ],
                  ),
                ),
      ),
    );
  }
}

class SaleDetailScreen extends StatefulWidget {
  const SaleDetailScreen({super.key, required this.saleId});
  final String saleId;
  @override
  State<SaleDetailScreen> createState() => _SaleDetailScreenState();
}

class _SaleDetailScreenState extends State<SaleDetailScreen> with ActionGuard {
  late Future<Sale> _future;
  bool _ready = false;
  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    if (!_ready) {
      _ready = true;
      _future = AppScope.of(context).repository.sale(widget.saleId);
    }
  }

  void _reload() => setState(() {
    _future = AppScope.of(context).repository.sale(widget.saleId);
  });
  Future<void> _pay(Sale sale) => runAction(() => _payAction(sale));

  Future<void> _payAction(Sale sale) async {
    final amount = TextEditingController(
      text: editableMoneyText(sale.outstandingBalance, sale.currency),
    );
    String method = 'Cash';
    final ok = await showDialog<bool>(
      context: context,
      builder:
          (c) => StatefulBuilder(
            builder:
                (c, setLocal) => AlertDialog(
                  scrollable: true,
                  title: Text(
                    tr(context, 'Record payment', 'Ghi nhận thanh toán'),
                  ),
                  content: Column(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      TextField(
                        controller: amount,
                        keyboardType: const TextInputType.numberWithOptions(
                          decimal: true,
                        ),
                        inputFormatters: [
                          CurrencyInputFormatter(currency: sale.currency),
                        ],
                        decoration: InputDecoration(
                          labelText: tr(context, 'Amount', 'Số tiền'),
                        ),
                      ),
                      const SizedBox(height: 10),
                      DropdownButtonFormField<String>(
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
    if (!mounted) return;
    if (ok == true) {
      try {
        await AppScope.of(context).repository.recordSalePayment(sale.id, {
          'amount': numberOf(amount.text, currency: sale.currency),
          'method': method,
        });
        if (mounted) _reload();
      } catch (e) {
        if (mounted) showMessage(context, readableError(e), error: true);
      }
    }
  }

  Future<void> _void(Sale sale) => runAction(() => _voidAction(sale));

  Future<void> _voidAction(Sale sale) async {
    final choice = await showVoidDocumentDialog(
      context,
      title: tr(context, 'Void this sale?', 'Hủy giao dịch?'),
      message: tr(
        context,
        'Stock will be restored. Existing payments can also be reversed.',
        'Tồn kho sẽ được khôi phục. Thanh toán có thể được hoàn tác.',
      ),
      hasPayments: sale.payments.any((p) => !p.isReversed),
    );
    if (choice == null || !mounted) return;
    try {
      await AppScope.of(context).repository.voidSale(
        widget.saleId,
        reversePayments: choice.reversePayments,
        reason: choice.reason.isEmpty ? null : choice.reason,
      );
      _reload();
    } catch (e) {
      if (mounted) showMessage(context, readableError(e), error: true);
    }
  }

  Future<void> _returnItems(Sale sale) =>
      runAction(() => _returnItemsAction(sale));

  Future<void> _returnItemsAction(Sale sale) async {
    final alreadyReturned = <String, double>{};
    for (final ret in sale.returns) {
      for (final item in ret.items) {
        alreadyReturned[item.saleItemId] =
            (alreadyReturned[item.saleItemId] ?? 0) + item.quantity;
      }
    }
    final returnableLines =
        sale.items
            .map(
              (line) => (
                line: line,
                remaining:
                    (line.quantity - (alreadyReturned[line.id] ?? 0))
                        .clamp(0, line.quantity)
                        .toDouble(),
              ),
            )
            .where((entry) => entry.remaining > 0)
            .toList();
    if (returnableLines.isEmpty) {
      showMessage(
        context,
        tr(
          context,
          'All items on this sale have already been returned.',
          'Toàn bộ sản phẩm trong đơn này đã được trả lại.',
        ),
        error: true,
      );
      return;
    }

    final controllers = {
      for (final entry in returnableLines)
        entry.line.id: TextEditingController(text: '0'),
    };
    final reasonController = TextEditingController();
    var restock = true;

    final confirmed = await showModalBottomSheet<bool>(
      context: context,
      isScrollControlled: true,
      builder:
          (sheetContext) => StatefulBuilder(
            builder:
                (sheetContext, setLocal) => SafeArea(
                  child: Padding(
                    padding: EdgeInsets.fromLTRB(
                      16,
                      16,
                      16,
                      MediaQuery.viewInsetsOf(sheetContext).bottom + 16,
                    ),
                    child: SingleChildScrollView(
                      child: Column(
                        mainAxisSize: MainAxisSize.min,
                        crossAxisAlignment: CrossAxisAlignment.stretch,
                        children: [
                          Text(
                            '${tr(context, 'Return items', 'Trả hàng')} · ${sale.saleNumber}',
                            style: Theme.of(context).textTheme.titleLarge,
                          ),
                          const SizedBox(height: 12),
                          for (final entry in returnableLines)
                            Padding(
                              padding: const EdgeInsets.only(bottom: 10),
                              child: Row(
                                children: [
                                  Expanded(
                                    child: Column(
                                      crossAxisAlignment:
                                          CrossAxisAlignment.start,
                                      children: [
                                        Text(
                                          entry.line.productName,
                                          style: const TextStyle(
                                            fontWeight: FontWeight.w700,
                                          ),
                                        ),
                                        Text(
                                          '${tr(context, 'Returnable', 'Có thể trả')}: ${stockQuantity(entry.remaining)} ${entry.line.unit}',
                                          style:
                                              Theme.of(
                                                context,
                                              ).textTheme.bodySmall,
                                        ),
                                      ],
                                    ),
                                  ),
                                  SizedBox(
                                    width: 84,
                                    child: TextField(
                                      controller: controllers[entry.line.id],
                                      keyboardType:
                                          const TextInputType.numberWithOptions(
                                            decimal: true,
                                          ),
                                      textAlign: TextAlign.right,
                                      decoration: InputDecoration(
                                        labelText: tr(context, 'Qty', 'SL'),
                                      ),
                                    ),
                                  ),
                                ],
                              ),
                            ),
                          CheckboxListTile(
                            contentPadding: EdgeInsets.zero,
                            value: restock,
                            onChanged:
                                (v) => setLocal(() => restock = v ?? true),
                            title: Text(
                              tr(
                                context,
                                'Add returned items back to stock',
                                'Cộng lại vào tồn kho',
                              ),
                            ),
                          ),
                          TextField(
                            controller: reasonController,
                            decoration: InputDecoration(
                              labelText: tr(context, 'Reason', 'Lý do'),
                            ),
                          ),
                          const SizedBox(height: 16),
                          FilledButton.icon(
                            onPressed: () => Navigator.pop(sheetContext, true),
                            icon: const Icon(Icons.assignment_return_outlined),
                            label: Text(
                              tr(
                                context,
                                'Confirm return',
                                'Xác nhận trả hàng',
                              ),
                            ),
                          ),
                        ],
                      ),
                    ),
                  ),
                ),
          ),
    );

    if (confirmed != true || !mounted) {
      for (final c in controllers.values) {
        c.dispose();
      }
      reasonController.dispose();
      return;
    }

    final payloadItems = <Json>[];
    for (final entry in returnableLines) {
      final qty = numberOf(controllers[entry.line.id]!.text);
      if (qty > 0) {
        payloadItems.add({
          'saleItemId': entry.line.id,
          'quantity': qty.clamp(0, entry.remaining).toDouble(),
        });
      }
    }
    final reasonText = reasonController.text.trim();
    for (final c in controllers.values) {
      c.dispose();
    }
    reasonController.dispose();

    if (payloadItems.isEmpty) {
      showMessage(
        context,
        tr(
          context,
          'Enter at least one return quantity.',
          'Vui lòng nhập số lượng trả cho ít nhất một sản phẩm.',
        ),
        error: true,
      );
      return;
    }

    try {
      await AppScope.of(context).repository.createSaleReturn(sale.id, {
        'items': payloadItems,
        'restockInventory': restock,
        if (reasonText.isNotEmpty) 'reason': reasonText,
      });
      if (mounted) {
        showMessage(
          context,
          tr(context, 'Return recorded', 'Đã ghi nhận trả hàng'),
        );
        _reload();
      }
    } catch (e) {
      if (mounted) showMessage(context, readableError(e), error: true);
    }
  }

  Future<void> _correct(Sale sale) async {
    final changed = await Navigator.push<bool>(
      context,
      MaterialPageRoute(builder: (_) => SaleFormScreen(correctingSale: sale)),
    );
    if (changed == true && mounted) {
      Navigator.pop(context, true);
    }
  }

  Future<void> _reverse(Sale sale, Payment payment) =>
      runAction(() => _reverseAction(sale, payment));

  Future<void> _reverseAction(Sale sale, Payment payment) async {
    final reason = TextEditingController();
    final ok = await showDialog<bool>(
      context: context,
      builder:
          (c) => AlertDialog(
            title: Text(
              tr(context, 'Reverse payment?', 'Hoàn tác thanh toán?'),
            ),
            content: TextField(
              controller: reason,
              decoration: InputDecoration(
                labelText: tr(context, 'Reason', 'Lý do'),
              ),
            ),
            actions: [
              TextButton(
                onPressed: () => Navigator.pop(c, false),
                child: Text(tr(context, 'Cancel', 'Hủy')),
              ),
              FilledButton(
                onPressed: () => Navigator.pop(c, true),
                child: Text(tr(context, 'Reverse', 'Hoàn tác')),
              ),
            ],
          ),
    );
    if (!mounted) return;
    if (ok == true) {
      try {
        await AppScope.of(context).repository.reverseSalePayment(
          sale.id,
          payment.id,
          reason.text.trim(),
        );
        if (mounted) _reload();
      } catch (e) {
        if (mounted) showMessage(context, readableError(e), error: true);
      }
    }
  }

  @override
  Widget build(BuildContext context) => guardActions(
    Scaffold(
      appBar: AppBar(
        title: Text(tr(context, 'Sale detail', 'Chi tiết giao dịch')),
      ),
      body: PagePadding(
        child: FutureBuilder<Sale>(
          future: _future,
          builder: (context, snapshot) {
            if (snapshot.connectionState != ConnectionState.done) {
              return const Center(child: CircularProgressIndicator());
            }
            if (snapshot.hasError) {
              return ErrorState(error: snapshot.error!, onRetry: _reload);
            }
            final s = snapshot.data!;
            return ListView(
              children: [
                PageIntro(
                  title: s.saleNumber,
                  subtitle: '${s.customerName} · ${shortDate(s.soldAt)}',
                  action: StatusPill(s.status),
                ),
                const SizedBox(height: 16),
                PaperCard(
                  child: Column(
                    children: [
                      for (final line in s.items)
                        Padding(
                          padding: const EdgeInsets.symmetric(vertical: 7),
                          child: Row(
                            children: [
                              Expanded(child: Text(line.productName)),
                              Text(
                                '${line.quantity} × ${money(line.unitPrice, s.currency)}',
                              ),
                              const SizedBox(width: 10),
                              Text(
                                money(line.lineTotal, s.currency),
                                style: const TextStyle(
                                  fontWeight: FontWeight.w700,
                                ),
                              ),
                            ],
                          ),
                        ),
                      const Divider(),
                      if (s.discountAmount > 0) ...[
                        Row(
                          children: [
                            Expanded(
                              child: Text(tr(context, 'Discount', 'Giảm giá')),
                            ),
                            Text('-${money(s.discountAmount, s.currency)}'),
                          ],
                        ),
                        const SizedBox(height: 4),
                      ],
                      if (s.returnedAmount > 0) ...[
                        Row(
                          children: [
                            Expanded(
                              child: Text(
                                tr(context, 'Returned', 'Đã trả hàng'),
                              ),
                            ),
                            Text('-${money(s.returnedAmount, s.currency)}'),
                          ],
                        ),
                        const SizedBox(height: 4),
                      ],
                      Row(
                        children: [
                          Text(
                            tr(context, 'Total', 'Tổng cộng'),
                            style: Theme.of(context).textTheme.titleLarge,
                          ),
                          const Spacer(),
                          Text(
                            money(s.totalAmount, s.currency),
                            style: Theme.of(context).textTheme.titleLarge,
                          ),
                        ],
                      ),
                    ],
                  ),
                ),
                const SizedBox(height: 12),
                PaperCard(
                  child: Column(
                    children: [
                      Row(
                        children: [
                          Expanded(
                            child: Text(tr(context, 'Paid', 'Đã thanh toán')),
                          ),
                          Text(money(s.paidAmount, s.currency)),
                        ],
                      ),
                      const SizedBox(height: 8),
                      Row(
                        children: [
                          Expanded(
                            child: Text(
                              tr(context, 'Outstanding', 'Còn nợ'),
                              style: const TextStyle(
                                fontWeight: FontWeight.w700,
                              ),
                            ),
                          ),
                          Text(
                            money(s.outstandingBalance, s.currency),
                            style: const TextStyle(fontWeight: FontWeight.w800),
                          ),
                        ],
                      ),
                    ],
                  ),
                ),
                if (s.payments.isNotEmpty) ...[
                  const SizedBox(height: 16),
                  Text(
                    tr(context, 'Payment history', 'Lịch sử thanh toán'),
                    style: Theme.of(context).textTheme.titleLarge,
                  ),
                  const SizedBox(height: 8),
                  ...s.payments.map(
                    (payment) => Padding(
                      padding: const EdgeInsets.only(bottom: 8),
                      child: PaperCard(
                        child: Row(
                          children: [
                            Icon(
                              payment.isReversed
                                  ? Icons.undo
                                  : Icons.payments_outlined,
                            ),
                            const SizedBox(width: 10),
                            Expanded(
                              child: Column(
                                crossAxisAlignment: CrossAxisAlignment.start,
                                children: [
                                  Text(
                                    money(payment.amount, payment.currency),
                                    style: const TextStyle(
                                      fontWeight: FontWeight.w800,
                                    ),
                                  ),
                                  Text(
                                    '${tr(context, payment.method, payment.method)} · ${compactDate(payment.paidAt)}',
                                    style:
                                        Theme.of(context).textTheme.bodySmall,
                                  ),
                                ],
                              ),
                            ),
                            if (!payment.isReversed &&
                                s.status != 'Voided' &&
                                AppScope.of(context).user!.canManage)
                              IconButton(
                                tooltip: tr(
                                  context,
                                  'Reverse customer payment',
                                  'Đảo khoản thanh toán khách hàng',
                                ),
                                onPressed: () => _reverse(s, payment),
                                icon: const Icon(Icons.undo),
                              ),
                          ],
                        ),
                      ),
                    ),
                  ),
                ],
                const SizedBox(height: 16),
                OutlinedButton.icon(
                  onPressed: () => showReceiptPreviewSheet(context, sale: s),
                  icon: const Icon(Icons.receipt_long_outlined),
                  label: Text(
                    tr(context, 'Receipt & Share', 'Xem & gửi phiếu bán hàng'),
                  ),
                ),
                if (s.status != 'Voided' &&
                    s.outstandingBalance > 0 &&
                    AppScope.of(context).user!.canManage) ...[
                  const SizedBox(height: 10),
                  FilledButton.icon(
                    onPressed: () => _pay(s),
                    icon: const Icon(Icons.payments_outlined),
                    label: Text(
                      tr(context, 'Record payment', 'Ghi nhận thanh toán'),
                    ),
                  ),
                ],
                if (s.status != 'Voided' &&
                    AppScope.of(context).user!.canManage) ...[
                  const SizedBox(height: 10),
                  OutlinedButton.icon(
                    onPressed: () => _returnItems(s),
                    icon: const Icon(Icons.assignment_return_outlined),
                    label: Text(tr(context, 'Return items', 'Trả hàng')),
                  ),
                  const SizedBox(height: 10),
                  OutlinedButton.icon(
                    onPressed: () => _correct(s),
                    icon: const Icon(Icons.edit_outlined),
                    label: Text(tr(context, 'Edit / Correct', 'Sửa đơn')),
                  ),
                  TextButton(
                    onPressed: () => _void(s),
                    style: TextButton.styleFrom(
                      foregroundColor: Theme.of(context).colorScheme.error,
                    ),
                    child: Text(tr(context, 'Void sale', 'Hủy giao dịch')),
                  ),
                ],
              ],
            );
          },
        ),
      ),
    ),
  );
}
