import 'package:flutter/material.dart';
import 'package:image_picker/image_picker.dart';

import '../../core/theme/tenvora_theme.dart';
import '../../core/utils/formatters.dart';
import '../../domain/models.dart';
import '../../state/app_controller.dart';
import '../widgets/receipt_photo.dart';

Future<bool> showCaptureReceiptSheet(
  BuildContext context, {
  String initialDocType = 'expense',
}) async {
  final saved = await showModalBottomSheet<bool>(
    context: context,
    isScrollControlled: true,
    useSafeArea: true,
    builder: (_) => CaptureReceiptSheet(initialDocType: initialDocType),
  );
  return saved == true;
}

class CaptureReceiptSheet extends StatefulWidget {
  const CaptureReceiptSheet({
    super.key,
    this.initialDocType = 'expense',
    this.pickImage,
    this.initialResult,
    this.initialDataUrl,
  });

  final String initialDocType;
  final Future<XFile?> Function(ImageSource source)? pickImage;
  final Json? initialResult;
  final String? initialDataUrl;

  @override
  State<CaptureReceiptSheet> createState() => _CaptureReceiptSheetState();
}

class _CaptureReceiptSheetState extends State<CaptureReceiptSheet> {
  final _formKey = GlobalKey<FormState>();
  final _vendorOrDesc = TextEditingController();
  final _amount = TextEditingController();
  final _category = TextEditingController();
  final _notes = TextEditingController();

  late String _docType =
      widget.initialDocType == 'purchase' ? 'purchase' : 'expense';
  DateTime _date = DateTime.now();
  String? _photoDataUrl;
  String? _serverFileUrl;
  String? _actionId;
  String? _originalIntent;
  bool _isPossibleDuplicate = false;
  String? _duplicateMessage;
  bool _analyzing = false;
  bool _saving = false;
  String? _error;
  bool _inReview = false;
  bool _initialized = false;

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    if (_initialized) return;
    _initialized = true;
    _photoDataUrl = widget.initialDataUrl;
    if (widget.initialResult != null) {
      _applyCaptureResult(widget.initialResult!);
    }
  }

  @override
  void dispose() {
    _vendorOrDesc.dispose();
    _amount.dispose();
    _category.dispose();
    _notes.dispose();
    super.dispose();
  }

  String _currency() => AppScope.of(context).user?.preferredCurrency ?? 'VND';

  Future<bool> _ensureAiConsent() async {
    final app = AppScope.of(context);
    final userId = app.user?.id;
    if (userId == null) return false;
    if (app.hasAiConsent) return true;
    final accepted = await showDialog<bool>(
      context: context,
      builder:
          (dialogContext) => AlertDialog(
            title: Text(tr(context, 'Before using AI', 'Trước khi dùng AI')),
            content: SingleChildScrollView(
              child: Text(
                tr(
                  context,
                  'Tenvora sends your question, conversation history and relevant business records (including customer and supplier names, balances, transactions and inventory) to Google Gemini to answer and prepare actions. Conversations are stored on Tenvora’s server. You confirm before records change. AI can make mistakes; avoid unnecessary sensitive information. Privacy policy: https://tenvora-client.onrender.com/privacy',
                  'Tenvora gửi câu hỏi, lịch sử hội thoại và dữ liệu kinh doanh liên quan (gồm tên khách hàng, nhà cung cấp, số dư, giao dịch và kho hàng) tới Google Gemini để trả lời và chuẩn bị thao tác. Hội thoại được lưu trên máy chủ Tenvora. Bạn xác nhận trước khi thay đổi sổ sách. AI có thể trả lời sai; tránh nhập thông tin nhạy cảm không cần thiết. Chính sách quyền riêng tư: https://tenvora-client.onrender.com/privacy',
                ),
              ),
            ),
            actions: [
              TextButton(
                onPressed: () => Navigator.pop(dialogContext, false),
                child: Text(tr(context, 'Not now', 'Để sau')),
              ),
              FilledButton(
                onPressed: () => Navigator.pop(dialogContext, true),
                child: Text(
                  tr(context, 'Agree and continue', 'Đồng ý và tiếp tục'),
                ),
              ),
            ],
          ),
    );
    if (!mounted || AppScope.of(context).user?.id != userId) return false;
    if (accepted == true) app.grantAiConsent();
    return accepted == true;
  }

  void _applyCaptureResult(Json result) {
    final draft =
        result['draft'] is Map
            ? Json.from(result['draft'] as Map)
            : const <String, dynamic>{};
    final duplicate =
        result['duplicate'] is Map
            ? Json.from(result['duplicate'] as Map)
            : const <String, dynamic>{};
    final intent =
        (result['intent'] ?? draft['documentType'] ?? _docType)
            .toString()
            .toLowerCase();
    final currency = (draft['currency'] ?? _currency()).toString();
    final total = (draft['totalAmount'] as num?) ?? 0;
    final parsedDate = DateTime.tryParse(draft['date']?.toString() ?? '');
    final vendor =
        (draft['vendor'] ?? draft['vendorName'] ?? draft['supplierName'] ?? '')
            .toString();
    final notes = (draft['notes'] ?? '').toString();
    final category = (draft['category'] ?? '').toString();
    final imageUrl =
        (draft['invoiceImageUrl'] ?? draft['fileUrl'])?.toString().trim();

    _actionId = result['actionId']?.toString();
    _originalIntent = intent == 'purchase' ? 'purchase' : 'expense';
    _docType = _originalIntent!;
    _vendorOrDesc.text = vendor.isNotEmpty ? vendor : notes;
    _amount.text = total > 0 ? editableMoneyText(total, currency) : '';
    _category.text =
        category.isNotEmpty
            ? category
            : (_docType == 'purchase' ? 'Inventory' : 'Supplies');
    _notes.text = notes;
    if (parsedDate != null) _date = parsedDate;
    if (imageUrl != null && imageUrl.isNotEmpty) _serverFileUrl = imageUrl;
    _isPossibleDuplicate =
        duplicate['isDuplicate'] == true ||
        duplicate['isPossibleDuplicate'] == true;
    _duplicateMessage =
        duplicate['duplicateReason']?.toString() ??
        duplicate['reason']?.toString() ??
        duplicate['message']?.toString();
    _inReview = true;
    _error = null;
  }

  Future<void> _capture(ImageSource source) async {
    if (_analyzing) return;
    if (!await _ensureAiConsent() || !mounted) return;

    setState(() {
      _analyzing = true;
      _error = null;
    });

    try {
      final file =
          await (widget.pickImage?.call(source) ??
              ImagePicker().pickImage(
                source: source,
                imageQuality: 75,
                maxWidth: 1800,
              ));
      if (file == null) {
        if (mounted) setState(() => _analyzing = false);
        return;
      }

      final bytes = await file.readAsBytes();
      final dataUrl = imageDataUrl(bytes);
      _photoDataUrl = dataUrl;
      if (!mounted) return;

      final result = await AppScope.of(
        context,
      ).repository.analyzeCapture(dataUrl: dataUrl, docTypeHint: _docType);
      if (!mounted) return;
      setState(() {
        _applyCaptureResult(result);
      });
    } catch (error) {
      if (!mounted) return;
      setState(() => _error = readableError(error));
    } finally {
      if (mounted) setState(() => _analyzing = false);
    }
  }

  Future<void> _pickDate() async {
    final picked = await showDatePicker(
      context: context,
      initialDate: _date,
      firstDate: DateTime(2020),
      lastDate: DateTime.now().add(const Duration(days: 365)),
    );
    if (picked != null && mounted) {
      setState(() => _date = picked);
    }
  }

  Future<void> _confirmAndRecord() async {
    if (_saving || !(_formKey.currentState?.validate() ?? false)) return;
    final app = AppScope.of(context);
    final currency = _currency();
    final amountValue = numberOf(
      _amount.text,
      locale: app.languageCode,
      currency: currency,
    );
    if (amountValue <= 0) {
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

    setState(() {
      _saving = true;
      _error = null;
    });

    try {
      final categoryValue =
          _category.text.trim().isEmpty
              ? (_docType == 'purchase' ? 'Inventory' : 'Supplies')
              : _category.text.trim();
      final vendorValue = _vendorOrDesc.text.trim();
      final notesValue = _notes.text.trim();

      if (_actionId != null &&
          _actionId!.isNotEmpty &&
          _docType == _originalIntent) {
        final overrides =
            _docType == 'purchase'
                ? <String, dynamic>{
                  'supplierName': vendorValue.isEmpty ? null : vendorValue,
                  'amount': amountValue,
                  'purchasedAt': _date.toUtc().toIso8601String(),
                  'description': notesValue.isEmpty ? null : notesValue,
                  if (_serverFileUrl != null)
                    'invoiceImageDataUrl': _serverFileUrl,
                }
                : <String, dynamic>{
                  'category': categoryValue,
                  'amount': amountValue,
                  'description':
                      vendorValue.isNotEmpty
                          ? vendorValue
                          : (notesValue.isEmpty ? null : notesValue),
                };

        await app.repository.confirmAiAction(_actionId!, overrides: overrides);
      } else {
        await app.repository.createExpense({
          'category': categoryValue,
          'amount': amountValue,
          'description':
              vendorValue.isNotEmpty
                  ? vendorValue
                  : (notesValue.isEmpty ? null : notesValue),
          'expenseDate': _date.toUtc().toIso8601String(),
          if (_serverFileUrl != null) 'receiptImageDataUrl': _serverFileUrl,
          if (_serverFileUrl == null && _photoDataUrl != null)
            'receiptImageDataUrl': _photoDataUrl,
        });
      }

      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            tr(
              context,
              'Receipt recorded successfully.',
              'Đã lưu phiếu từ hóa đơn.',
            ),
          ),
        ),
      );
      Navigator.pop(context, true);
    } catch (error) {
      if (!mounted) return;
      setState(() => _error = readableError(error));
    } finally {
      if (mounted) setState(() => _saving = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final app = AppScope.of(context);
    final currency = _currency();
    final previewUrl = _serverFileUrl ?? _photoDataUrl;
    final bottomInset = MediaQuery.viewInsetsOf(context).bottom;

    return Padding(
      padding: EdgeInsets.fromLTRB(20, 16, 20, 20 + bottomInset),
      child: SingleChildScrollView(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Row(
              children: [
                Expanded(
                  child: Text(
                    _inReview
                        ? tr(context, 'Review receipt', 'Kiểm tra hóa đơn')
                        : tr(context, 'Scan receipt', 'Quét hóa đơn'),
                    style: Theme.of(context).textTheme.titleLarge,
                  ),
                ),
                IconButton(
                  tooltip: tr(context, 'Close', 'Đóng'),
                  onPressed: () => Navigator.pop(context, false),
                  icon: const Icon(Icons.close),
                ),
              ],
            ),
            const SizedBox(height: 12),
            if (!_inReview) ...[
              Text(
                tr(
                  context,
                  'Take a photo or choose a receipt image. Tenvora will extract the details for you to review before saving.',
                  'Chụp hoặc chọn ảnh hóa đơn. Tenvora sẽ đọc thông tin để bạn kiểm tra trước khi lưu.',
                ),
              ),
              const SizedBox(height: 16),
              if (_analyzing) ...[
                const Center(child: CircularProgressIndicator()),
                const SizedBox(height: 12),
                Text(
                  tr(context, 'Reading receipt…', 'Đang đọc hóa đơn…'),
                  textAlign: TextAlign.center,
                ),
              ] else ...[
                FilledButton.icon(
                  style: FilledButton.styleFrom(
                    minimumSize: const Size.fromHeight(48),
                  ),
                  onPressed: () => _capture(ImageSource.camera),
                  icon: const Icon(Icons.camera_alt_outlined),
                  label: Text(tr(context, 'Take photo', 'Chụp ảnh')),
                ),
                const SizedBox(height: 10),
                OutlinedButton.icon(
                  style: OutlinedButton.styleFrom(
                    minimumSize: const Size.fromHeight(48),
                  ),
                  onPressed: () => _capture(ImageSource.gallery),
                  icon: const Icon(Icons.photo_library_outlined),
                  label: Text(tr(context, 'Choose photo', 'Chọn ảnh')),
                ),
              ],
            ] else ...[
              if (previewUrl != null && previewUrl.isNotEmpty) ...[
                ReceiptPhoto(value: previewUrl, languageCode: app.languageCode),
                const SizedBox(height: 12),
              ],
              if (_isPossibleDuplicate) ...[
                Container(
                  padding: const EdgeInsets.all(12),
                  decoration: BoxDecoration(
                    color: TenvoraColors.amber.withValues(alpha: 0.14),
                    border: Border.all(
                      color: TenvoraColors.amber.withValues(alpha: 0.55),
                    ),
                    borderRadius: BorderRadius.circular(12),
                  ),
                  child: Row(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      const Icon(
                        Icons.warning_amber_rounded,
                        color: TenvoraColors.amber,
                      ),
                      const SizedBox(width: 8),
                      Expanded(
                        child: Text(
                          _duplicateMessage?.isNotEmpty == true
                              ? _duplicateMessage!
                              : tr(
                                context,
                                'Possible duplicate receipt detected.',
                                'Cảnh báo: Có thể trùng lặp với phiếu đã lưu.',
                              ),
                        ),
                      ),
                    ],
                  ),
                ),
                const SizedBox(height: 12),
              ],
              Form(
                key: _formKey,
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    SegmentedButton<String>(
                      segments: [
                        ButtonSegment(
                          value: 'expense',
                          label: Text(tr(context, 'Expense', 'Chi phí')),
                          icon: const Icon(Icons.receipt_long_outlined),
                        ),
                        ButtonSegment(
                          value: 'purchase',
                          label: Text(tr(context, 'Purchase', 'Đơn nhập')),
                          icon: const Icon(Icons.shopping_bag_outlined),
                        ),
                      ],
                      selected: {_docType},
                      onSelectionChanged: (selection) {
                        setState(() => _docType = selection.first);
                      },
                    ),
                    const SizedBox(height: 12),
                    TextFormField(
                      controller: _vendorOrDesc,
                      decoration: InputDecoration(
                        labelText:
                            _docType == 'purchase'
                                ? tr(context, 'Supplier', 'Nhà cung cấp')
                                : tr(context, 'Description', 'Mô tả'),
                      ),
                    ),
                    const SizedBox(height: 12),
                    TextFormField(
                      controller: _amount,
                      keyboardType: TextInputType.numberWithOptions(
                        decimal: !isZeroDecimalCurrency(currency),
                      ),
                      inputFormatters: [
                        CurrencyInputFormatter(currency: currency),
                      ],
                      decoration: InputDecoration(
                        labelText: tr(context, 'Total amount', 'Tổng tiền'),
                        suffixText: currency,
                      ),
                      validator: (value) {
                        final parsed = numberOf(
                          value ?? '',
                          locale: app.languageCode,
                          currency: currency,
                        );
                        if (parsed <= 0) {
                          return tr(
                            context,
                            'Enter an amount greater than 0.',
                            'Nhập số tiền lớn hơn 0.',
                          );
                        }
                        return null;
                      },
                    ),
                    const SizedBox(height: 12),
                    TextFormField(
                      controller: _category,
                      decoration: InputDecoration(
                        labelText: tr(context, 'Category', 'Danh mục'),
                      ),
                    ),
                    const SizedBox(height: 12),
                    OutlinedButton.icon(
                      style: OutlinedButton.styleFrom(
                        minimumSize: const Size.fromHeight(48),
                        alignment: Alignment.centerLeft,
                      ),
                      onPressed: _pickDate,
                      icon: const Icon(Icons.calendar_today_outlined),
                      label: Text(compactDate(_date)),
                    ),
                    const SizedBox(height: 12),
                    TextFormField(
                      controller: _notes,
                      maxLines: 2,
                      decoration: InputDecoration(
                        labelText: tr(context, 'Notes', 'Ghi chú'),
                      ),
                    ),
                    const SizedBox(height: 16),
                    FilledButton.icon(
                      style: FilledButton.styleFrom(
                        minimumSize: const Size.fromHeight(48),
                      ),
                      onPressed: _saving ? null : _confirmAndRecord,
                      icon:
                          _saving
                              ? const SizedBox(
                                width: 18,
                                height: 18,
                                child: CircularProgressIndicator(
                                  strokeWidth: 2,
                                ),
                              )
                              : const Icon(Icons.check_circle_outline),
                      label: Text(
                        tr(context, 'Confirm & Record', 'Lưu phiếu'),
                      ),
                    ),
                    const SizedBox(height: 8),
                    TextButton(
                      onPressed:
                          _saving
                              ? null
                              : () => setState(() {
                                _inReview = false;
                                _error = null;
                              }),
                      child: Text(tr(context, 'Retake photo', 'Chụp lại')),
                    ),
                  ],
                ),
              ),
            ],
            if (_error != null) ...[
              const SizedBox(height: 12),
              Text(
                _error!,
                style: TextStyle(color: Theme.of(context).colorScheme.error),
              ),
            ],
          ],
        ),
      ),
    );
  }
}
