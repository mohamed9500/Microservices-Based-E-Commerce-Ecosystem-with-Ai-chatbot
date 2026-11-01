
import { Link } from 'react-router-dom';
import type { ReactNode } from 'react';
import { ErrorState, PageTitle, Spinner } from '../components/Ui';
import { api } from '../lib/api';
import { money } from '../lib/format';
import { useAsync } from '../lib/hooks';
import type { AdminStock, OrderStats, Paged, Product, User } from '../lib/types';

type IconName =
  | 'revenue'
  | 'orders'
  | 'average'
  | 'customers'
  | 'products'
  | 'stock';

function DashboardIcon({ name }: { name: IconName }) {
  const common = {
    fill: 'none',
    stroke: 'currentColor',
    strokeWidth: 1.8,
    strokeLinecap: 'round' as const,
    strokeLinejoin: 'round' as const,
  };

  const paths: Record<IconName, ReactNode> = {
    revenue: (
      <>
        <rect x="3" y="5" width="18" height="14" rx="2" />
        <path d="M3 10h18M16 14h2" />
      </>
    ),
    orders: (
      <>
        <rect x="5" y="4" width="14" height="17" rx="2" />
        <path d="M9 4.5h6M9 10h6M9 14h6M9 18h4" />
      </>
    ),
    average: (
      <>
        <path d="M4 19V5M4 19h16M8 15l4-4 3 2 5-6" />
        <path d="M16 7h4v4" />
      </>
    ),
    customers: (
      <>
        <circle cx="9" cy="8" r="3" />
        <path d="M3 20v-2a6 6 0 0 1 12 0v2M17 6a3 3 0 0 1 0 6M17 15a5 5 0 0 1 4 5" />
      </>
    ),
    products: (
      <>
        <path d="m12 2 9 5-9 5-9-5 9-5Z" />
        <path d="M3 7v10l9 5 9-5V7M12 12v10" />
      </>
    ),
    stock: (
      <>
        <path d="M12 3 2 21h20L12 3Z" />
        <path d="M12 9v5M12 18h.01" />
      </>
    ),
  };

  return (
    <svg
      viewBox="0 0 24 24"
      width="23"
      height="23"
      aria-hidden="true"
      {...common}
    >
      {paths[name]}
    </svg>
  );
}

type MetricCardProps = {
  label: string;
  value: ReactNode;
  hint?: string;
  icon: IconName;
  accent: 'indigo' | 'blue' | 'emerald' | 'violet' | 'amber' | 'rose';
};

const accents = {
  indigo: 'bg-indigo-50 text-indigo-600',
  blue: 'bg-blue-50 text-blue-600',
  emerald: 'bg-emerald-50 text-emerald-600',
  violet: 'bg-violet-50 text-violet-600',
  amber: 'bg-amber-50 text-amber-600',
  rose: 'bg-rose-50 text-rose-600',
};

function MetricCard({
  label,
  value,
  hint,
  icon,
  accent,
}: MetricCardProps) {
  return (
    <div
      className="
        group min-w-0 rounded-2xl border border-slate-200
        bg-white p-5 shadow-sm
        transition-all duration-200
        hover:-translate-y-1 hover:border-indigo-200
        hover:shadow-lg hover:shadow-indigo-100/50
      "
    >
      <div className="flex items-start justify-between gap-3">
        <p className="text-sm font-medium text-slate-500">
          {label}
        </p>

        <div
          className={`flex h-11 w-11 shrink-0 items-center justify-center rounded-xl ${accents[accent]} transition-transform duration-200 group-hover:scale-110`}
        >
          <DashboardIcon name={icon} />
        </div>
      </div>

      <div className="mt-3 text-2xl font-bold tracking-tight text-slate-900 sm:text-3xl">
        {value}
      </div>

      {hint && (
        <p className="mt-2 text-xs text-slate-500">
          {hint}
        </p>
      )}
    </div>
  );
}

const quickActions = [
  {
    label: 'Manage Products',
    description: 'View and update your catalog',
    to: '/admin/products',
    icon: 'products' as const,
  },
  {
    label: 'Manage Orders',
    description: 'Review customer orders',
    to: '/admin/orders',
    icon: 'orders' as const,
  },
  {
    label: 'Inventory',
    description: 'Check stock availability',
    to: '/admin/inventory',
    icon: 'stock' as const,
  },
];

export default function Dashboard() {
  const d = useAsync(async (signal) => {
    const [stats, users, products, low] = await Promise.all([
      api<OrderStats>('/api/admin/orders/stats?days=30', { signal }),
      api<Paged<User>>('/api/admin/users?pageSize=1', { signal }),
      api<Paged<Product>>(
        '/api/products?includeInactive=true&pageSize=1',
        { signal }
      ),
      api<Paged<AdminStock>>(
        '/api/admin/inventory?lowOnly=true&pageSize=1',
        { signal }
      ),
    ]);

    return {
      stats,
      users: users.totalCount,
      products: products.totalCount,
      low: low.totalCount,
    };
  }, []);

  if (d.loading) return <Spinner />;

  if (d.error || !d.data) {
    return (
      <ErrorState
        message={d.error ?? 'Failed to load'}
        onRetry={d.reload}
      />
    );
  }

  const { stats, users, products, low } = d.data;

  const inProgress =
    stats.byStatus.Pending +
    stats.byStatus.AwaitingPayment;

  return (
    <div className="space-y-8">
      <div className="rounded-2xl border border-indigo-100 bg-gradient-to-r from-indigo-50 via-white to-violet-50 p-5 sm:p-6">
        <div className="flex flex-wrap items-center justify-between gap-4">
          <div>
            <PageTitle sub="Live figures from the Order, Identity, Catalog and Inventory services.">
              Overview
            </PageTitle>
          </div>

          <span className="rounded-full border border-indigo-100 bg-white px-3 py-1.5 text-xs font-semibold text-indigo-600">
            Store Overview
          </span>
        </div>
      </div>

      <section aria-label="Store statistics">
        <div className="mb-4 flex items-center justify-between">
          <h2 className="text-lg font-bold text-slate-900">
            Performance Overview
          </h2>
          <span className="text-xs text-slate-500">
            Orders: last 30 days
          </span>
        </div>

        <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
          <MetricCard
            label="Revenue (confirmed orders)"
            value={money(stats.revenue)}
            hint="Confirmed, shipped and delivered"
            icon="revenue"
            accent="indigo"
          />

          <MetricCard
            label="Orders"
            value={stats.totalOrders}
            hint={`${inProgress} in progress`}
            icon="orders"
            accent="blue"
          />

          <MetricCard
            label="Average order value"
            value={money(stats.averageOrderValue)}
            icon="average"
            accent="emerald"
          />

          <MetricCard
            label="Customers & staff"
            value={users}
            icon="customers"
            accent="violet"
          />

          <MetricCard
            label="Products"
            value={products}
            icon="products"
            accent="amber"
          />

          <MetricCard
            label="Low / out of stock"
            value={
              <Link
                className="text-indigo-600 transition-colors hover:text-indigo-800 hover:underline"
                to="/admin/inventory"
              >
                {low}
              </Link>
            }
            hint="View inventory details"
            icon="stock"
            accent="rose"
          />
        </div>
      </section>

      <section aria-labelledby="quick-actions-heading">
        <div className="mb-4">
          <h2
            id="quick-actions-heading"
            className="text-lg font-bold text-slate-900"
          >
            Quick Actions
          </h2>
          <p className="mt-1 text-sm text-slate-500">
            Navigate to your daily management tasks
          </p>
        </div>

        <div className="grid gap-4 md:grid-cols-3">
          {quickActions.map((action) => (
            <Link
              key={action.to}
              to={action.to}
              className="
                group flex items-center gap-4 rounded-2xl
                border border-slate-200 bg-white p-4 shadow-sm
                transition-all duration-200
                hover:-translate-y-0.5 hover:border-indigo-200
                hover:shadow-md
                focus-visible:outline focus-visible:outline-2
                focus-visible:outline-indigo-500
              "
            >
              <div className="flex h-12 w-12 shrink-0 items-center justify-center rounded-xl bg-indigo-50 text-indigo-600">
                <DashboardIcon name={action.icon} />
              </div>

              <div className="min-w-0 flex-1">
                <h3 className="text-sm font-bold text-slate-900">
                  {action.label}
                </h3>
                <p className="mt-1 text-xs text-slate-500">
                  {action.description}
                </p>
              </div>

              <span
                aria-hidden="true"
                className="text-lg text-slate-400 transition-transform duration-200 group-hover:translate-x-1"
              >
                →
              </span>
            </Link>
          ))}
        </div>
      </section>
    </div>
  );
}
