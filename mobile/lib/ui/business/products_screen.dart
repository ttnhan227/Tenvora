import 'package:flutter/material.dart';
import 'package:image_picker/image_picker.dart';

import '../../core/network/api_client.dart';
import '../../core/theme/tenvora_theme.dart';
import '../../core/utils/formatters.dart';
import '../../data/tenvora_repository.dart';
import '../../domain/models.dart';
import '../../state/app_controller.dart';
import '../widgets/common.dart';
import '../widgets/action_guard.dart';
import '../widgets/search_controller.dart';

Widget buildProductPhoto(
  BuildContext context,
  String? raw, {
  double height = 150,
  double? width,
  BoxFit fit = BoxFit.cover,
}) {
  Widget unavailable() => SizedBox(
    height: height,
    width: width,
    child: Center(
      child: Text(tr(context, 'Photo unavailable', 'Không hiển thị được ảnh')),
    ),
  );
  final trimmed = raw?.trim();
  if (trimmed == null || trimmed.isEmpty) return unavailable();
  final resolved = ApiClient.resolveMediaUrl(trimmed);
  if (resolved.startsWith('http://') || resolved.startsWith('https://')) {
    final token = AppScope.maybeOf(context)?.sessionStore.accessToken;
    return Image.network(
      resolved,
      headers: ApiClient.mediaAuthHeaders(token, resolved),
      height: height,
      width: width,
      fit: fit,
      errorBuilder: (_, _, _) => unavailable(),
    );
  }
  final bytes = dataUrlBytes(trimmed);
  if (bytes == null) return unavailable();
  return Image.memory(
    bytes,
    height: height,
    width: width,
    fit: fit,
    errorBuilder: (_, _, _) => unavailable(),
  );
}

Future<bool> showPhysicalStockCheckDialog(
  BuildContext context,
  Product product,
) async {
  final result =
      await showDialog<({double target, String reason, String notes})>(
        context: context,
        builder: (_) => _PhysicalStockCheckDialog(product: product),
      );
  if (result == null || !context.mounted) return false;
  try {
    await AppScope.of(context).repository.adjustStock({
      'productId': product.id,
      'adjustmentQuantity': 0,
      'targetQuantity': result.target,
      'reason': result.reason,
      if (result.notes.isNotEmpty) 'notes': result.notes,
    });
    return true;
  } catch (e) {
    if (context.mounted) showMessage(context, readableError(e), error: true);
    return false;
  }
}

class _PhysicalStockCheckDialog extends StatefulWidget {
  const _PhysicalStockCheckDialog({required this.product});
  final Product product;

  @override
  State<_PhysicalStockCheckDialog> createState() =>
      _PhysicalStockCheckDialogState();
}

class _PhysicalStockCheckDialogState extends State<_PhysicalStockCheckDialog> {
  late final _actual = TextEditingController(
    text: editableNumberText(widget.product.stockQuantity),
  );
  final _notes = TextEditingController();
  String _selectedReason = 'physical_count';
  String? _validationError;

  @override
  void dispose() {
    _actual.dispose();
    _notes.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final product = widget.product;
    final reasons = [
      ('physical_count', tr(context, 'Physical count', 'Kiểm kê')),
      ('spoilage', tr(context, 'Spoilage / Loss', 'Hư hỏng / Hao hụt')),
      ('restock', tr(context, 'Small restock', 'Nhập lẻ')),
      ('return', tr(context, 'Return', 'Trả hàng')),
      ('gift', tr(context, 'Gift / Sample', 'Quà tặng')),
      ('other', tr(context, 'Other', 'Khác')),
    ];
    final rawText = _actual.text.trim();
    final parsedTarget =
        rawText.isEmpty ? product.stockQuantity : numberOf(rawText);
    final diff = parsedTarget - product.stockQuantity;
    final diffSign = diff > 0 ? '+' : '';

    return AlertDialog(
      scrollable: true,
      title: Text(
        '${tr(context, 'Stock check', 'Kiểm kho')} · ${product.name}',
      ),
      content: Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Text(
            '${tr(context, 'Current stock', 'Tồn hiện tại')}: '
            '${stockQuantity(product.stockQuantity)} ${product.unit}',
            style: Theme.of(context).textTheme.bodyMedium,
          ),
          const SizedBox(height: 12),
          TextField(
            controller: _actual,
            autofocus: true,
            keyboardType: const TextInputType.numberWithOptions(decimal: true),
            onChanged: (_) => setState(() => _validationError = null),
            decoration: InputDecoration(
              labelText: tr(context, 'Actual count', 'Tồn thực tế'),
              suffixText: product.unit,
            ),
          ),
          const SizedBox(height: 8),
          Text(
            '${tr(context, 'Difference', 'Chênh lệch')}: '
            '$diffSign${stockQuantity(diff)} ${product.unit}',
            style: TextStyle(
              fontWeight: FontWeight.w700,
              color:
                  diff < 0
                      ? TenvoraColors.danger
                      : diff > 0
                      ? TenvoraColors.forest
                      : Theme.of(context).textTheme.bodySmall?.color,
            ),
          ),
          const SizedBox(height: 12),
          Wrap(
            spacing: 8,
            runSpacing: 8,
            children: [
              for (final (code, label) in reasons)
                ChoiceChip(
                  label: Text(label),
                  selected: _selectedReason == code,
                  onSelected: (_) => setState(() => _selectedReason = code),
                ),
            ],
          ),
          const SizedBox(height: 12),
          TextField(
            controller: _notes,
            decoration: InputDecoration(
              labelText: tr(context, 'Notes', 'Ghi chú'),
            ),
          ),
          if (_validationError != null) ...[
            const SizedBox(height: 8),
            Text(
              _validationError!,
              style: TextStyle(color: Theme.of(context).colorScheme.error),
            ),
          ],
        ],
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.pop(context),
          child: Text(tr(context, 'Cancel', 'Hủy')),
        ),
        FilledButton(
          onPressed: () {
            final text = _actual.text.trim();
            final target = numberOf(text);
            if (text.isEmpty || target < 0) {
              setState(
                () =>
                    _validationError = tr(
                      context,
                      'Count cannot be negative',
                      'Số tồn thực tế không thể âm',
                    ),
              );
              return;
            }
            if ((target - product.stockQuantity).abs() < 0.00005) {
              setState(
                () =>
                    _validationError = tr(
                      context,
                      'No change to save',
                      'Số tồn không thay đổi',
                    ),
              );
              return;
            }
            Navigator.pop(context, (
              target: target,
              reason: _selectedReason,
              notes: _notes.text.trim(),
            ));
          },
          child: Text(tr(context, 'Save count', 'Lưu kiểm kho')),
        ),
      ],
    );
  }
}

Future<void> showProductMovementsSheet(
  BuildContext context,
  Product product,
) async {
  try {
    final items = await AppScope.of(
      context,
    ).repository.productMovements(product.id);
    if (!context.mounted) return;
    await showModalBottomSheet<void>(
      context: context,
      useSafeArea: true,
      builder:
          (c) => Padding(
            padding: const EdgeInsets.all(16),
            child: Column(
              children: [
                Row(
                  children: [
                    Expanded(
                      child: Text(
                        '${tr(context, 'Stock movements', 'Biến động kho')} · ${product.name}',
                        style: Theme.of(context).textTheme.headlineSmall,
                      ),
                    ),
                    IconButton(
                      tooltip: tr(context, 'Close', 'Đóng'),
                      onPressed: () => Navigator.pop(c),
                      icon: const Icon(Icons.close),
                    ),
                  ],
                ),
                const SizedBox(height: 8),
                Expanded(
                  child:
                      items.isEmpty
                          ? EmptyState(
                            icon: Icons.history,
                            title: tr(
                              context,
                              'No stock movements yet',
                              'Chưa có biến động kho',
                            ),
                            message: '',
                          )
                          : ListView.separated(
                            itemCount: items.length,
                            separatorBuilder: (_, _) => const Divider(),
                            itemBuilder: (_, i) {
                              final item = items[i];
                              final delta = jsonDouble(
                                item['quantityDelta'] ??
                                    item['adjustmentQuantity'],
                              );
                              final type =
                                  (item['type'] ?? 'adjustment').toString();
                              final occurred = DateTime.tryParse(
                                (item['occurredAt'] ?? item['adjustedAt'] ?? '')
                                    .toString(),
                              );
                              final typeLabel = switch (type) {
                                'sale' => tr(context, 'Sale', 'Bán hàng'),
                                'purchase' => tr(
                                  context,
                                  'Purchase',
                                  'Nhập hàng',
                                ),
                                'sale_void' => tr(
                                  context,
                                  'Voided sale',
                                  'Huỷ đơn bán',
                                ),
                                'purchase_void' => tr(
                                  context,
                                  'Voided purchase',
                                  'Huỷ đơn nhập',
                                ),
                                _ => tr(context, 'Stock check', 'Kiểm kho'),
                              };
                              final ref =
                                  (item['reference'] ?? item['reason'] ?? '')
                                      .toString();
                              final note =
                                  (item['notes'] ?? '').toString().trim();
                              final afterVal = item['quantityAfter'];
                              return ListTile(
                                leading: Icon(
                                  delta >= 0
                                      ? Icons.add_circle_outline
                                      : Icons.remove_circle_outline,
                                  color:
                                      delta >= 0
                                          ? TenvoraColors.forest
                                          : TenvoraColors.danger,
                                ),
                                title: Text(
                                  '${delta >= 0 ? '+' : ''}${stockQuantity(delta)} ${product.unit} · $typeLabel',
                                  style: const TextStyle(
                                    fontWeight: FontWeight.w700,
                                  ),
                                ),
                                subtitle: Text(
                                  [
                                    if (occurred != null)
                                      shortDateTime(occurred),
                                    if (ref.isNotEmpty) ref,
                                    if (note.isNotEmpty) note,
                                  ].join(' · '),
                                ),
                                trailing:
                                    afterVal != null
                                        ? Text(
                                          '→ ${stockQuantity(jsonDouble(afterVal))}',
                                          style: const TextStyle(
                                            fontWeight: FontWeight.w700,
                                          ),
                                        )
                                        : null,
                              );
                            },
                          ),
                ),
              ],
            ),
          ),
    );
  } catch (e) {
    if (context.mounted) showMessage(context, readableError(e), error: true);
  }
}

class ProductsScreen extends StatefulWidget {
  const ProductsScreen({super.key});
  @override
  State<ProductsScreen> createState() => _ProductsScreenState();
}

class _ProductsScreenState extends State<ProductsScreen> {
  late final _search = DebouncedSearchController(() {
    if (!mounted) return;
    _page = 1;
    _reload();
  });
  late Future<PagedResult<Product>> _future;
  bool _ready = false;
  int _page = 1;
  String _status = 'Active';
  String? _stockFilter;
  String? _categoryFilter;
  List<String> _categories = const [];
  @override
  void dispose() {
    _search.dispose();
    super.dispose();
  }

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    if (!_ready) {
      _ready = true;
      _load();
    }
  }

  void _load() {
    final repo = AppScope.of(context).repository;
    _future = repo.products(
      search: _search.text,
      page: _page,
      active: _status == 'All' ? null : _status == 'Active',
      stock: _stockFilter,
      category: _categoryFilter,
    );
    _loadCategories(repo);
  }

  Future<void> _loadCategories(TenvoraRepository repo) async {
    try {
      final list = await repo.productCategories();
      if (mounted) {
        setState(() => _categories = list);
      }
    } catch (_) {
      // Non-blocking: keep existing categories if offline or unmocked.
    }
  }

  void _reload() => setState(_load);
  Future<void> _edit([Product? value]) async {
    if (await showModalBottomSheet<bool>(
          context: context,
          isScrollControlled: true,
          useSafeArea: true,
          builder: (_) => _ProductForm(product: value),
        ) ==
        true) {
      if (mounted) _reload();
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: Text(tr(context, 'Products & inventory', 'Sản phẩm & kho')),
    ),
    floatingActionButton:
        AppScope.of(context).user!.canManage
            ? FloatingActionButton.extended(
              onPressed: () => _edit(),
              icon: const Icon(Icons.add),
              label: Text(tr(context, 'Product', 'Sản phẩm')),
            )
            : null,
    body: PagePadding(
      child: Column(
        children: [
          OfflineCacheBanner(onRetry: _reload),
          TextField(
            controller: _search,
            onSubmitted: (_) => _search.searchNow(),
            decoration: InputDecoration(
              hintText: tr(context, 'Search name or SKU', 'Tìm tên hoặc SKU'),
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
          DropdownButtonFormField<String>(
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
          ),
          const SizedBox(height: 8),
          Align(
            alignment: Alignment.centerLeft,
            child: Wrap(
              spacing: 8,
              runSpacing: 8,
              children: [
                FilterChip(
                  label: Text(tr(context, 'All stock', 'Tất cả kho')),
                  selected: _stockFilter == null,
                  onSelected: (_) {
                    _stockFilter = null;
                    _page = 1;
                    _reload();
                  },
                ),
                FilterChip(
                  label: Text(tr(context, 'Low stock', 'Sắp hết')),
                  selected: _stockFilter == 'low_stock',
                  onSelected: (selected) {
                    _stockFilter = selected ? 'low_stock' : null;
                    _page = 1;
                    _reload();
                  },
                ),
                FilterChip(
                  label: Text(tr(context, 'Out of stock', 'Hết hàng')),
                  selected: _stockFilter == 'out_of_stock',
                  onSelected: (selected) {
                    _stockFilter = selected ? 'out_of_stock' : null;
                    _page = 1;
                    _reload();
                  },
                ),
              ],
            ),
          ),
          if (_categories.isNotEmpty || _categoryFilter != null) ...[
            const SizedBox(height: 8),
            SizedBox(
              height: 40,
              child: ListView(
                scrollDirection: Axis.horizontal,
                children: [
                  Padding(
                    padding: const EdgeInsets.only(right: 8),
                    child: FilterChip(
                      label: Text(
                        tr(context, 'All categories', 'Tất cả danh mục'),
                      ),
                      selected: _categoryFilter == null,
                      onSelected: (_) {
                        _categoryFilter = null;
                        _page = 1;
                        _reload();
                      },
                    ),
                  ),
                  for (final cat in _categories)
                    Padding(
                      padding: const EdgeInsets.only(right: 8),
                      child: FilterChip(
                        label: Text(cat),
                        selected:
                            _categoryFilter?.toLowerCase() == cat.toLowerCase(),
                        onSelected: (selected) {
                          _categoryFilter = selected ? cat : null;
                          _page = 1;
                          _reload();
                        },
                      ),
                    ),
                ],
              ),
            ),
          ],
          const SizedBox(height: 12),
          Expanded(
            child: FutureBuilder<PagedResult<Product>>(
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
                    icon: Icons.inventory_2_outlined,
                    title: tr(
                      context,
                      'No products found',
                      'Không tìm thấy sản phẩm',
                    ),
                    message: tr(
                      context,
                      'Build your catalog and track stock here.',
                      'Tạo danh mục và theo dõi tồn kho tại đây.',
                    ),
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
                      final p = items[i];
                      final canManage = AppScope.of(context).user!.canManage;
                      final isOutOfStock =
                          p.trackInventory && p.stockQuantity <= 0;
                      return PaperCard(
                        onTap: canManage ? () => _edit(p) : null,
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.stretch,
                          children: [
                            Row(
                              children: [
                                if (p.imageDataUrl?.trim().isNotEmpty ?? false)
                                  ClipRRect(
                                    borderRadius: BorderRadius.circular(12),
                                    child: buildProductPhoto(
                                      context,
                                      p.imageDataUrl,
                                      height: 48,
                                      width: 48,
                                    ),
                                  )
                                else
                                  Container(
                                    width: 48,
                                    height: 48,
                                    decoration: BoxDecoration(
                                      color: Theme.of(context)
                                          .colorScheme
                                          .primary
                                          .withValues(alpha: .1),
                                      borderRadius: BorderRadius.circular(12),
                                    ),
                                    child: Icon(
                                      Icons.inventory_2_outlined,
                                      color:
                                          Theme.of(context).colorScheme.primary,
                                    ),
                                  ),
                                const SizedBox(width: 12),
                                Expanded(
                                  child: Column(
                                    crossAxisAlignment:
                                        CrossAxisAlignment.start,
                                    children: [
                                      Row(
                                        children: [
                                          Flexible(
                                            child: Text(
                                              p.name,
                                              style: const TextStyle(
                                                fontWeight: FontWeight.w700,
                                              ),
                                            ),
                                          ),
                                          if (isOutOfStock) ...[
                                            const SizedBox(width: 6),
                                            StatusPill(
                                              tr(
                                                context,
                                                'Out of stock',
                                                'Hết hàng',
                                              ),
                                              positive: false,
                                            ),
                                          ] else if (p.lowStock) ...[
                                            const SizedBox(width: 6),
                                            StatusPill(
                                              tr(
                                                context,
                                                'Low stock',
                                                'Sắp hết',
                                              ),
                                              positive: false,
                                            ),
                                          ],
                                        ],
                                      ),
                                      Text(
                                        [
                                          if (p.category?.isNotEmpty ?? false)
                                            p.category!,
                                          if (p.sku?.isNotEmpty ?? false)
                                            p.sku!,
                                          p.unit,
                                        ].join(' · '),
                                        style:
                                            Theme.of(
                                              context,
                                            ).textTheme.bodySmall,
                                      ),
                                    ],
                                  ),
                                ),
                                Column(
                                  crossAxisAlignment: CrossAxisAlignment.end,
                                  children: [
                                    Text(
                                      money(p.defaultPrice, p.currency),
                                      style: const TextStyle(
                                        fontWeight: FontWeight.w800,
                                      ),
                                    ),
                                    if (p.trackInventory)
                                      Text(
                                        '${stockQuantity(p.stockQuantity)} ${p.unit}',
                                        style: TextStyle(
                                          fontSize: 12,
                                          color:
                                              (isOutOfStock || p.lowStock)
                                                  ? TenvoraColors.danger
                                                  : null,
                                        ),
                                      ),
                                  ],
                                ),
                              ],
                            ),
                            if (p.trackInventory && canManage) ...[
                              const SizedBox(height: 10),
                              Row(
                                children: [
                                  Expanded(
                                    child: OutlinedButton.icon(
                                      onPressed: () async {
                                        final changed =
                                            await showPhysicalStockCheckDialog(
                                              context,
                                              p,
                                            );
                                        if (changed && mounted) _reload();
                                      },
                                      icon: const Icon(
                                        Icons.fact_check_outlined,
                                        size: 18,
                                      ),
                                      label: Text(
                                        tr(context, 'Stock check', 'Kiểm kho'),
                                      ),
                                    ),
                                  ),
                                  const SizedBox(width: 8),
                                  IconButton.outlined(
                                    tooltip: tr(
                                      context,
                                      'Stock movements',
                                      'Biến động kho',
                                    ),
                                    onPressed:
                                        () => showProductMovementsSheet(
                                          context,
                                          p,
                                        ),
                                    icon: const Icon(Icons.history),
                                  ),
                                ],
                              ),
                            ],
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

class _ProductForm extends StatefulWidget {
  const _ProductForm({this.product});
  final Product? product;
  @override
  State<_ProductForm> createState() => _ProductFormState();
}

class _ProductFormState extends State<_ProductForm> with ActionGuard {
  final _form = GlobalKey<FormState>();
  late final _name = TextEditingController(text: widget.product?.name);
  late final _sku = TextEditingController(text: widget.product?.sku);
  late final _category = TextEditingController(text: widget.product?.category);
  late final _unit = TextEditingController(
    text: widget.product?.unit ?? 'item',
  );
  late final _price = TextEditingController(
    text: editableMoneyText(
      widget.product?.defaultPrice,
      widget.product?.currency ?? 'VND',
    ),
  );
  late final _cost = TextEditingController(
    text: editableMoneyText(
      widget.product?.costPrice,
      widget.product?.currency ?? 'VND',
    ),
  );
  late final _stock = TextEditingController(
    text: editableNumberText(widget.product?.stockQuantity ?? 0),
  );
  late final _minimum = TextEditingController(
    text: editableNumberText(widget.product?.minStockLevel),
  );
  late bool _track = widget.product?.trackInventory ?? true;
  late final _notes = TextEditingController(text: widget.product?.notes);
  late bool _active = widget.product?.isActive ?? true;
  bool _busy = false;
  String? _imageData;
  bool _removeImage = false;
  bool _pickingImage = false;
  String? _imageError;
  @override
  void dispose() {
    _name.dispose();
    _sku.dispose();
    _category.dispose();
    _unit.dispose();
    _price.dispose();
    _cost.dispose();
    _stock.dispose();
    _minimum.dispose();
    _notes.dispose();
    super.dispose();
  }

  Future<void> _pickImage() async {
    if (_pickingImage || _busy) return;
    setState(() {
      _pickingImage = true;
      _imageError = null;
    });
    try {
      final file = await ImagePicker().pickImage(
        source: ImageSource.gallery,
        imageQuality: 78,
        maxWidth: 1600,
      );
      if (file == null) return;
      final bytes = await file.readAsBytes();
      if (!mounted) return;
      setState(() {
        _imageData = imageDataUrl(bytes);
        _removeImage = false;
      });
    } catch (_) {
      if (mounted) {
        setState(
          () =>
              _imageError = tr(
                context,
                'Could not select a photo. Please try again.',
                'Không chọn được ảnh. Vui lòng thử lại.',
              ),
        );
      }
    } finally {
      if (mounted) setState(() => _pickingImage = false);
    }
  }

  Widget _photoPreview() => buildProductPhoto(
    context,
    _imageData ?? widget.product?.imageDataUrl,
    height: 150,
    fit: BoxFit.cover,
  );

  Future<void> _save() => runAction(() => _saveAction());

  Future<void> _saveAction() async {
    if (!(_form.currentState?.validate() ?? false)) return;
    setState(() => _busy = true);
    try {
      final currency =
          widget.product?.currency ??
          AppScope.of(context).user?.preferredCurrency ??
          'VND';
      final input = {
        'name': _name.text.trim(),
        'sku': _sku.text.trim(),
        'category':
            _category.text.trim().isEmpty ? null : _category.text.trim(),
        'unit': _unit.text.trim(),
        'defaultPrice': numberOf(_price.text, currency: currency),
        'costPrice': numberOf(_cost.text, currency: currency),
        'stockQuantity': numberOf(_stock.text),
        'minStockLevel': _minimum.text.isEmpty ? null : numberOf(_minimum.text),
        'trackInventory': _track,
        'isActive': _active,
        'notes': _notes.text.trim(),
        if (_imageData != null) 'imageDataUrl': _imageData,
        if (_removeImage) 'removeImage': true,
      };
      final repo = AppScope.of(context).repository;
      if (widget.product == null) {
        await repo.createProduct(input);
      } else {
        await repo.updateProduct(widget.product!.id, {
          ...input,
          if (widget.product!.updatedAt != null)
            'expectedUpdatedAtUtc': widget.product!.updatedAt,
        });
      }
      if (mounted) Navigator.pop(context, true);
    } catch (e) {
      if (mounted) showMessage(context, readableError(e), error: true);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _adjust() => runAction(() => _adjustAction());

  Future<void> _adjustAction() async {
    final changed = await showPhysicalStockCheckDialog(
      context,
      widget.product!,
    );
    if (changed && mounted) Navigator.pop(context, true);
  }

  Future<void> _history() =>
      showProductMovementsSheet(context, widget.product!);

  Future<void> _remove() => runAction(() => _removeAction());

  Future<void> _removeAction() async {
    if (!await confirm(
      context,
      title: tr(context, 'Remove product?', 'Xóa sản phẩm?'),
      message: tr(
        context,
        'Products used in transactions are archived.',
        'Sản phẩm đã có giao dịch sẽ được lưu trữ.',
      ),
      destructive: true,
    )) {
      return;
    }
    if (!mounted) return;
    try {
      await AppScope.of(context).repository.deleteProduct(widget.product!.id);
      if (mounted) Navigator.pop(context, true);
    } catch (e) {
      if (mounted) showMessage(context, readableError(e), error: true);
    }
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
                      widget.product == null
                          ? tr(context, 'New product', 'Sản phẩm mới')
                          : tr(context, 'Edit product', 'Sửa sản phẩm'),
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
                  labelText: tr(context, 'Product name', 'Tên sản phẩm'),
                ),
                validator:
                    (v) =>
                        (v?.trim().isEmpty ?? true)
                            ? tr(context, 'Required', 'Bắt buộc')
                            : null,
              ),
              const SizedBox(height: 12),
              TextFormField(
                controller: _category,
                maxLength: 80,
                decoration: InputDecoration(
                  labelText: tr(
                    context,
                    'Category (optional)',
                    'Danh mục (không bắt buộc)',
                  ),
                  hintText: tr(
                    context,
                    'e.g. Beverages, Dry Goods',
                    'Ví dụ: Đồ uống, Thực phẩm khô',
                  ),
                  counterText: '',
                ),
              ),
              const SizedBox(height: 12),
              Row(
                children: [
                  Expanded(
                    child: TextFormField(
                      controller: _sku,
                      decoration: const InputDecoration(labelText: 'SKU'),
                    ),
                  ),
                  const SizedBox(width: 10),
                  Expanded(
                    child: TextFormField(
                      controller: _unit,
                      decoration: InputDecoration(
                        labelText: tr(context, 'Unit', 'Đơn vị'),
                      ),
                      validator:
                          (v) =>
                              (v?.trim().isEmpty ?? true)
                                  ? tr(context, 'Required', 'Bắt buộc')
                                  : null,
                    ),
                  ),
                ],
              ),
              const SizedBox(height: 12),
              Row(
                children: [
                  Expanded(
                    child: TextFormField(
                      controller: _price,
                      keyboardType: const TextInputType.numberWithOptions(
                        decimal: true,
                      ),
                      inputFormatters: [
                        CurrencyInputFormatter(
                          currency:
                              widget.product?.currency ??
                              AppScope.of(context).user?.preferredCurrency ??
                              'VND',
                        ),
                      ],
                      decoration: InputDecoration(
                        labelText: tr(context, 'Sale price', 'Giá bán'),
                      ),
                      validator: (v) {
                        final currency =
                            widget.product?.currency ??
                            AppScope.of(context).user?.preferredCurrency ??
                            'VND';
                        return (v?.trim().isEmpty ?? true) ||
                                !RegExp(
                                  r'^[-+]?\d[\d.,\s]*$',
                                ).hasMatch(v!.trim()) ||
                                numberOf(v, currency: currency) < 0
                            ? tr(context, 'Enter a price', 'Nhập giá')
                            : null;
                      },
                    ),
                  ),
                  const SizedBox(width: 10),
                  Expanded(
                    child: TextFormField(
                      controller: _cost,
                      keyboardType: const TextInputType.numberWithOptions(
                        decimal: true,
                      ),
                      inputFormatters: [
                        CurrencyInputFormatter(
                          currency:
                              widget.product?.currency ??
                              AppScope.of(context).user?.preferredCurrency ??
                              'VND',
                        ),
                      ],
                      decoration: InputDecoration(
                        labelText: tr(context, 'Cost', 'Giá vốn'),
                      ),
                    ),
                  ),
                ],
              ),
              SwitchListTile(
                contentPadding: EdgeInsets.zero,
                title: Text(tr(context, 'Track inventory', 'Theo dõi tồn kho')),
                value: _track,
                onChanged: (v) => setState(() => _track = v),
              ),
              if (_track)
                Row(
                  children: [
                    Expanded(
                      child: TextFormField(
                        controller: _stock,
                        enabled: widget.product == null,
                        keyboardType: TextInputType.number,
                        decoration: InputDecoration(
                          labelText: tr(context, 'Opening stock', 'Tồn đầu'),
                        ),
                      ),
                    ),
                    const SizedBox(width: 10),
                    Expanded(
                      child: TextFormField(
                        controller: _minimum,
                        keyboardType: TextInputType.number,
                        decoration: InputDecoration(
                          labelText: tr(
                            context,
                            'Low stock at',
                            'Cảnh báo khi',
                          ),
                        ),
                      ),
                    ),
                  ],
                ),
              const SizedBox(height: 12),
              if ((_imageData ?? widget.product?.imageDataUrl) != null &&
                  !_removeImage)
                ClipRRect(
                  borderRadius: BorderRadius.circular(14),
                  child: _photoPreview(),
                ),
              Row(
                children: [
                  Expanded(
                    child: OutlinedButton.icon(
                      onPressed: _busy || _pickingImage ? null : _pickImage,
                      icon: const Icon(Icons.image_outlined),
                      label: Text(
                        (_imageData ?? widget.product?.imageDataUrl) == null ||
                                _removeImage
                            ? tr(
                              context,
                              'Add product photo',
                              'Thêm ảnh sản phẩm',
                            )
                            : tr(context, 'Replace photo', 'Thay ảnh'),
                      ),
                    ),
                  ),
                  if ((_imageData ?? widget.product?.imageDataUrl) != null &&
                      !_removeImage)
                    IconButton(
                      tooltip: tr(
                        context,
                        'Remove product photo',
                        'Xóa ảnh sản phẩm',
                      ),
                      onPressed:
                          () => setState(() {
                            _imageData = null;
                            _removeImage = true;
                          }),
                      icon: const Icon(Icons.delete_outline),
                    ),
                ],
              ),
              if (_imageError != null)
                Text(
                  _imageError!,
                  style: TextStyle(color: Theme.of(context).colorScheme.error),
                ),
              if (_pickingImage) const LinearProgressIndicator(),
              const SizedBox(height: 12),
              TextField(
                controller: _notes,
                maxLines: 2,
                decoration: InputDecoration(
                  labelText: tr(context, 'Notes', 'Ghi chú'),
                ),
              ),
              if (widget.product != null)
                SwitchListTile(
                  title: Text(tr(context, 'Active', 'Đang hoạt động')),
                  value: _active,
                  onChanged: (value) => setState(() => _active = value),
                ),
              const SizedBox(height: 20),
              FilledButton(
                onPressed: _busy ? null : _save,
                child: Text(tr(context, 'Save product', 'Lưu sản phẩm')),
              ),
              if (widget.product != null && _track)
                Row(
                  children: [
                    Expanded(
                      child: OutlinedButton.icon(
                        onPressed: _busy ? null : _adjust,
                        icon: const Icon(Icons.tune),
                        label: Text(
                          tr(context, 'Adjust stock', 'Điều chỉnh kho'),
                        ),
                      ),
                    ),
                    const SizedBox(width: 8),
                    IconButton.outlined(
                      tooltip: tr(
                        context,
                        'Stock adjustment history',
                        'Lịch sử điều chỉnh kho',
                      ),
                      onPressed: _history,
                      icon: const Icon(Icons.history),
                    ),
                  ],
                ),
              if (widget.product != null)
                TextButton(
                  onPressed: _remove,
                  style: TextButton.styleFrom(
                    foregroundColor: Theme.of(context).colorScheme.error,
                  ),
                  child: Text(tr(context, 'Remove product', 'Xóa sản phẩm')),
                ),
            ],
          ),
        ),
      ),
    ),
  );
}
