import 'package:flutter/material.dart';

import '../../core/utils/formatters.dart';
import '../agent/agent_screen.dart';
import '../business/customers_screen.dart';
import '../business/sales_screen.dart';
import '../dashboard/dashboard_screen.dart';
import '../more/more_screen.dart';
import '../widgets/common.dart';
import '../widgets/language_picker.dart';

class AppShell extends StatefulWidget {
  const AppShell({super.key});
  @override
  State<AppShell> createState() => _AppShellState();
}

class _AppShellState extends State<AppShell> {
  int _index = 0;
  final _screens = const [
    DashboardScreen(),
    SalesScreen(embedded: true),
    CustomersScreen(embedded: true),
    MoreScreen(),
  ];

  void _openAgent(BuildContext context) {
    Navigator.push(
      context,
      MaterialPageRoute(
        builder:
            (_) => Scaffold(
              appBar: AppBar(
                title: Text(tr(context, 'Tenvora Agent', 'Trợ lý Tenvora')),
              ),
              body: const AgentScreen(),
            ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final titles = [
      tr(context, 'Overview', 'Tổng quan'),
      tr(context, 'Sales', 'Bán hàng'),
      tr(context, 'Customers', 'Khách hàng'),
      tr(context, 'More', 'Thêm'),
    ];
    final destinations = [
      NavigationDestination(
        icon: const Icon(Icons.space_dashboard_outlined),
        selectedIcon: const Icon(Icons.space_dashboard),
        label: tr(context, 'Home', 'Trang chủ'),
      ),
      NavigationDestination(
        icon: const Icon(Icons.receipt_long_outlined),
        selectedIcon: const Icon(Icons.receipt_long),
        label: tr(context, 'Sales', 'Bán hàng'),
      ),
      NavigationDestination(
        icon: const Icon(Icons.people_outline),
        selectedIcon: const Icon(Icons.people),
        label: tr(context, 'Customers', 'Khách hàng'),
      ),
      NavigationDestination(
        icon: const Icon(Icons.grid_view_outlined),
        selectedIcon: const Icon(Icons.grid_view),
        label: tr(context, 'More', 'Thêm'),
      ),
    ];
    return Scaffold(
      appBar: AppBar(
        title: Row(
          children: [
            const TenvoraMark(size: 34),
            const SizedBox(width: 10),
            Expanded(
              child: Text(titles[_index], overflow: TextOverflow.ellipsis),
            ),
          ],
        ),
        actions: [
          IconButton(
            tooltip: tr(context, 'Tenvora Agent', 'Trợ lý Tenvora'),
            icon: const Icon(Icons.auto_awesome_outlined),
            onPressed: () => _openAgent(context),
          ),
          const LanguageButton(),
          const SizedBox(width: 4),
        ],
      ),
      body: LayoutBuilder(
        builder: (context, constraints) {
          if (constraints.maxWidth < 600) {
            return IndexedStack(index: _index, children: _screens);
          }
          return Row(
            children: [
              NavigationRail(
                selectedIndex: _index,
                labelType:
                    constraints.maxWidth >= 840
                        ? NavigationRailLabelType.all
                        : NavigationRailLabelType.selected,
                onDestinationSelected:
                    (value) => setState(() => _index = value),
                destinations:
                    destinations
                        .map(
                          (destination) => NavigationRailDestination(
                            icon: destination.icon,
                            selectedIcon: destination.selectedIcon,
                            label: Text(destination.label),
                          ),
                        )
                        .toList(),
              ),
              const VerticalDivider(width: 1),
              Expanded(child: IndexedStack(index: _index, children: _screens)),
            ],
          );
        },
      ),
      bottomNavigationBar:
          MediaQuery.sizeOf(context).width < 600
              ? NavigationBar(
                selectedIndex: _index,
                onDestinationSelected:
                    (value) => setState(() => _index = value),
                destinations: destinations,
              )
              : null,
    );
  }
}
