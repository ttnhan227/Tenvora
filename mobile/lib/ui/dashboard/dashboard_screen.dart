import 'package:flutter/material.dart';

import '../../core/theme/tenvora_theme.dart';
import '../../core/utils/formatters.dart';
import '../../domain/models.dart';
import '../../state/app_controller.dart';
import '../../data/tenvora_repository.dart';
import '../business/customers_screen.dart';
import '../business/expenses_screen.dart';
import '../business/products_screen.dart';
import '../business/purchases_screen.dart';
import '../business/sales_screen.dart';
import '../business/suppliers_screen.dart';
import '../management/management_screens.dart';
import '../widgets/common.dart';

class DashboardScreen extends StatefulWidget {
  const DashboardScreen({super.key});
  @override
  State<DashboardScreen> createState() => _DashboardScreenState();
}

class _DashboardScreenState extends State<DashboardScreen> {
  String _period = 'today';
  late Future<Dashboard> _future;

  TenvoraRepository? _observedRepository;
  void _recordsChanged() {
    if (mounted) setState(_load);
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
    if (!(_initialized)) {
      _initialized = true;
      _load();
    }
  }

  bool _initialized = false;
  void _load() {
    _future = AppScope.of(context).repository.dashboard(period: _period);
  }

  Future<void> _refresh() async {
    setState(_load);
    await _future;
  }

  void _open(Widget page) => Navigator.push(
    context,
    MaterialPageRoute(builder: (_) => page),
  ).then((_) {
    if (mounted) setState(_load);
  });

  @override
  Widget build(BuildContext context) => PagePadding(
    child: RefreshIndicator(
      onRefresh: _refresh,
      child: FutureBuilder<Dashboard>(
        future: _future,
        builder: (context, snapshot) {
          if (snapshot.connectionState != ConnectionState.done) {
            return const Center(child: CircularProgressIndicator());
          }
          if (snapshot.hasError) {
            return ListView(
              children: [
                ErrorState(
                  error: snapshot.error!,
                  onRetry: () => setState(_load),
                ),
              ],
            );
          }
          final data = snapshot.data!;
          return ListView(
            children: [
              OfflineCacheBanner(onRetry: () => setState(_load)),
              LayoutBuilder(
                builder: (context, constraints) {
                  final greeting = Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        tr(
                          context,
                          'Good day, {name}',
                          'Chào, {name}',
                        ).replaceAll(
                          '{name}',
                          AppScope.of(context).user!.displayName,
                        ),
                        style: Theme.of(context).textTheme.headlineSmall,
                      ),
                      Text(
                        AppScope.of(context).user!.companyName,
                        style: TextStyle(
                          color: Theme.of(context).colorScheme.onSurfaceVariant,
                        ),
                      ),
                    ],
                  );
                  final period = DropdownButton<String>(
                    value: _period,
                    underline: const SizedBox(),
                    items: [
                      DropdownMenuItem(
                        value: 'today',
                        child: Text(tr(context, 'Today', 'Hôm nay')),
                      ),
                      DropdownMenuItem(
                        value: 'week',
                        child: Text(tr(context, 'Week', 'Tuần')),
                      ),
                      DropdownMenuItem(
                        value: 'month',
                        child: Text(tr(context, 'Month', 'Tháng')),
                      ),
                    ],
                    onChanged:
                        (value) => setState(() {
                          _period = value!;
                          _load();
                        }),
                  );
                  if (constraints.maxWidth < 440) {
                    return Column(
                      crossAxisAlignment: CrossAxisAlignment.stretch,
                      children: [
                        greeting,
                        Align(
                          alignment: AlignmentDirectional.centerEnd,
                          child: period,
                        ),
                      ],
                    );
                  }
                  return Row(children: [Expanded(child: greeting), period]);
                },
              ),
              const SizedBox(height: 18),
              LayoutBuilder(
                builder: (context, constraints) {
                  const spacing = 10.0;
                  const minCardWidth = 136.0;
                  final columns =
                      ((constraints.maxWidth + spacing) /
                              (minCardWidth + spacing))
                          .floor()
                          .clamp(1, 4)
                          .toInt();
                  final cardWidth =
                      (constraints.maxWidth - spacing * (columns - 1)) /
                      columns;
                  final metrics = [
                    MetricCard(
                      label: tr(context, 'Revenue', 'Doanh thu'),
                      value: money(data.periodSales, data.currency),
                      icon: Icons.trending_up,
                      onTap: () => _open(const SalesScreen(embedded: false)),
                    ),
                    MetricCard(
                      label: tr(context, 'Net profit', 'Lợi nhuận ròng'),
                      value: money(data.periodNetProfit, data.currency),
                      icon: Icons.insights_outlined,
                      accent:
                          data.periodNetProfit < 0
                              ? TenvoraColors.danger
                              : null,
                      onTap: () => _open(const ReportsScreen()),
                    ),
                    MetricCard(
                      label: tr(context, 'Customer debt', 'Khách còn nợ'),
                      value: money(data.outstandingCustomers, data.currency),
                      icon: Icons.account_balance_wallet_outlined,
                      accent: TenvoraColors.amber,
                      onTap:
                          () => _open(
                            const CustomersScreen(initialOnlyWithDebt: true),
                          ),
                    ),
                    MetricCard(
                      label: tr(context, 'Supplier debt', 'Nợ nhà cung cấp'),
                      value: money(data.outstandingSuppliers, data.currency),
                      icon: Icons.inventory_2_outlined,
                      accent: TenvoraColors.amber,
                      onTap: () => _open(const SuppliersScreen()),
                    ),
                  ];
                  return Wrap(
                    spacing: spacing,
                    runSpacing: spacing,
                    children: [
                      for (final metric in metrics)
                        SizedBox(width: cardWidth, child: metric),
                    ],
                  );
                },
              ),
              const SizedBox(height: 22),
              Text(
                tr(context, 'Quick actions', 'Thao tác nhanh'),
                style: Theme.of(context).textTheme.titleLarge,
              ),
              const SizedBox(height: 10),
              SizedBox(
                height: 92,
                child: ListView(
                  scrollDirection: Axis.horizontal,
                  children: [
                    _Quick(
                      icon: Icons.people_outline,
                      label: tr(context, 'Customers', 'Khách hàng'),
                      onTap: () => _open(const CustomersScreen()),
                    ),
                    _Quick(
                      icon: Icons.inventory_2_outlined,
                      label: tr(context, 'Products', 'Sản phẩm'),
                      onTap: () => _open(const ProductsScreen()),
                    ),
                    _Quick(
                      icon: Icons.local_shipping_outlined,
                      label: tr(context, 'Purchases', 'Nhập hàng'),
                      onTap: () => _open(const PurchasesScreen()),
                    ),
                    _Quick(
                      icon: Icons.payments_outlined,
                      label: tr(context, 'Expenses', 'Chi phí'),
                      onTap: () => _open(const ExpensesScreen()),
                    ),
                  ],
                ),
              ),
              const SizedBox(height: 22),
              Text(
                tr(context, 'Cash movement', 'Dòng tiền'),
                style: Theme.of(context).textTheme.titleLarge,
              ),
              const SizedBox(height: 10),
              PaperCard(
                child: Column(
                  children: [
                    _MoneyRow(
                      tr(context, 'Customer payments', 'Thu từ khách'),
                      data.periodPayments,
                      data.currency,
                      true,
                    ),
                    const Divider(),
                    _MoneyRow(
                      tr(context, 'Supplier payments', 'Trả nhà cung cấp'),
                      data.periodSupplierPayments,
                      data.currency,
                      false,
                    ),
                    const Divider(),
                    _MoneyRow(
                      tr(context, 'Expenses', 'Chi phí'),
                      data.periodExpenses,
                      data.currency,
                      false,
                    ),
                  ],
                ),
              ),
              const SizedBox(height: 12),
              PaperCard(
                child: _MoneyRow(
                  tr(context, 'Purchases (accrued)', 'Nhập hàng phát sinh'),
                  data.periodPurchases,
                  data.currency,
                  false,
                ),
              ),
              if (data.unpaidCustomers.isNotEmpty) ...[
                const SizedBox(height: 22),
                Row(
                  children: [
                    Expanded(
                      child: Text(
                        tr(context, 'Customers with balance', 'Khách đang nợ'),
                        style: Theme.of(context).textTheme.titleLarge,
                      ),
                    ),
                    TextButton(
                      onPressed:
                          () => _open(
                            const CustomersScreen(initialOnlyWithDebt: true),
                          ),
                      child: Text(tr(context, 'All', 'Tất cả')),
                    ),
                  ],
                ),
                const SizedBox(height: 8),
                ...data.unpaidCustomers
                    .take(5)
                    .map(
                      (c) => Padding(
                        padding: const EdgeInsets.only(bottom: 8),
                        child: PaperCard(
                          onTap:
                              () => _open(
                                CustomerDetailScreen(
                                  customerId: c.id,
                                  initialCustomer: c,
                                ),
                              ),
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
                                            Theme.of(
                                              context,
                                            ).textTheme.bodySmall,
                                      ),
                                  ],
                                ),
                              ),
                              Text(
                                money(c.outstandingBalance, c.currency),
                                style: TextStyle(
                                  fontWeight: FontWeight.w800,
                                  color: Theme.of(context).colorScheme.error,
                                ),
                              ),
                            ],
                          ),
                        ),
                      ),
                    ),
              ],
              const SizedBox(height: 22),
              Text(
                tr(context, 'Recent activity', 'Hoạt động gần đây'),
                style: Theme.of(context).textTheme.titleLarge,
              ),
              const SizedBox(height: 10),
              if (data.recentActivity.isEmpty)
                EmptyState(
                  icon: Icons.history,
                  title: tr(context, 'No activity yet', 'Chưa có hoạt động'),
                  message: tr(
                    context,
                    'New sales and purchases will appear here.',
                    'Bán hàng và nhập hàng mới sẽ hiện ở đây.',
                  ),
                )
              else
                ...data.recentActivity
                    .take(6)
                    .map(
                      (item) => Padding(
                        padding: const EdgeInsets.only(bottom: 8),
                        child: PaperCard(
                          child: Row(
                            children: [
                              CircleAvatar(
                                backgroundColor: Theme.of(
                                  context,
                                ).colorScheme.primary.withValues(alpha: .1),
                                child: Icon(
                                  item.type.toLowerCase().contains('sale')
                                      ? Icons.receipt_long
                                      : Icons.swap_horiz,
                                  color: Theme.of(context).colorScheme.primary,
                                ),
                              ),
                              const SizedBox(width: 12),
                              Expanded(
                                child: Column(
                                  crossAxisAlignment: CrossAxisAlignment.start,
                                  children: [
                                    Text(
                                      item.title,
                                      style: const TextStyle(
                                        fontWeight: FontWeight.w700,
                                      ),
                                    ),
                                    Text(
                                      item.detail,
                                      maxLines: 1,
                                      overflow: TextOverflow.ellipsis,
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
                                    money(item.amount, data.currency),
                                    style: const TextStyle(
                                      fontWeight: FontWeight.w700,
                                    ),
                                  ),
                                  Text(
                                    compactDate(item.occurredAt),
                                    style:
                                        Theme.of(context).textTheme.bodySmall,
                                  ),
                                ],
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

class _Quick extends StatelessWidget {
  const _Quick({required this.icon, required this.label, required this.onTap});
  final IconData icon;
  final String label;
  final VoidCallback onTap;
  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.only(right: 10),
    child: SizedBox(
      width: 108,
      child: PaperCard(
        onTap: onTap,
        padding: const EdgeInsets.all(12),
        child: Column(
          mainAxisAlignment: MainAxisAlignment.center,
          children: [
            Icon(icon, color: Theme.of(context).colorScheme.primary),
            const SizedBox(height: 8),
            Text(
              label,
              maxLines: 1,
              style: const TextStyle(fontSize: 12, fontWeight: FontWeight.w700),
            ),
          ],
        ),
      ),
    ),
  );
}

class _MoneyRow extends StatelessWidget {
  const _MoneyRow(this.label, this.value, this.currency, this.incoming);
  final String label;
  final double value;
  final String currency;
  final bool incoming;
  @override
  Widget build(BuildContext context) => Row(
    children: [
      Icon(
        incoming ? Icons.south_west : Icons.north_east,
        size: 18,
        color:
            incoming
                ? Theme.of(context).colorScheme.primary
                : TenvoraColors.amber,
      ),
      const SizedBox(width: 10),
      Expanded(child: Text(label)),
      Text(
        money(value, currency),
        style: const TextStyle(fontWeight: FontWeight.w700),
      ),
    ],
  );
}
