
import { useState } from 'react';
import type { ReactNode } from 'react';
import { NavLink, Outlet, useLocation } from 'react-router-dom';

type IconName =
  | 'dashboard'
  | 'products'
  | 'categories'
  | 'inventory'
  | 'orders'
  | 'customers'
  | 'reviews'
  | 'reports'
  | 'monitoring';

const links: {
  to: string;
  label: string;
  icon: IconName;
}[] = [
  { to: '/admin', label: 'Overview', icon: 'dashboard' },
  { to: '/admin/products', label: 'Products', icon: 'products' },
  { to: '/admin/categories', label: 'Categories', icon: 'categories' },
  { to: '/admin/inventory', label: 'Inventory', icon: 'inventory' },
  { to: '/admin/orders', label: 'Orders', icon: 'orders' },
  { to: '/admin/customers', label: 'Customers', icon: 'customers' },
  { to: '/admin/reviews', label: 'Reviews', icon: 'reviews' },
  { to: '/admin/reports', label: 'Sales report', icon: 'reports' },
  { to: '/admin/monitoring', label: 'Monitoring', icon: 'monitoring' },
];

function AdminIcon({
  name,
  size = 20,
}: {
  name: IconName;
  size?: number;
}) {
  const paths: Record<IconName, ReactNode> = {
    dashboard: (
      <>
        <rect x="3" y="3" width="7" height="7" rx="1" />
        <rect x="14" y="3" width="7" height="7" rx="1" />
        <rect x="3" y="14" width="7" height="7" rx="1" />
        <rect x="14" y="14" width="7" height="7" rx="1" />
      </>
    ),
    products: (
      <>
        <path d="m12 2 9 5-9 5-9-5 9-5Z" />
        <path d="M3 7v10l9 5 9-5V7M12 12v10" />
      </>
    ),
    categories: (
      <>
        <rect x="3" y="3" width="7" height="7" rx="1" />
        <rect x="14" y="3" width="7" height="7" rx="1" />
        <rect x="3" y="14" width="7" height="7" rx="1" />
        <rect x="14" y="14" width="7" height="7" rx="1" />
      </>
    ),
    inventory: (
      <>
        <path d="M3 9h18v12H3zM3 9l2-6h14l2 6" />
        <path d="M9 13h6M12 9v12" />
      </>
    ),
    orders: (
      <>
        <rect x="5" y="4" width="14" height="17" rx="2" />
        <path d="M9 4.5h6M9 10h6M9 14h6M9 18h4" />
      </>
    ),
    customers: (
      <>
        <circle cx="9" cy="8" r="3" />
        <path d="M3 20v-2a6 6 0 0 1 12 0v2M17 6a3 3 0 0 1 0 6M17 15a5 5 0 0 1 4 5" />
      </>
    ),
    reviews: (
      <path d="m12 3 2.8 5.7 6.2.9-4.5 4.4 1.1 6.2L12 17.3l-5.6 2.9 1.1-6.2L3 9.6l6.2-.9L12 3Z" />
    ),
    reports: (
      <>
        <path d="M4 20V4M4 20h16" />
        <path d="M8 16v-5M13 16V8M18 16V5" />
      </>
    ),
    monitoring: (
      <>
        <path d="M3 12h4l3-7 4 14 3-7h4" />
      </>
    ),
  };

  return (
    <svg
      width={size}
      height={size}
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth={1.8}
      strokeLinecap="round"
      strokeLinejoin="round"
      aria-hidden="true"
    >
      {paths[name]}
    </svg>
  );
}

export function AdminLayout() {
  const [menuOpen, setMenuOpen] = useState(false);
  const location = useLocation();

  const currentPage =
    links.find(({ to }) =>
      to === '/admin'
        ? location.pathname === '/admin' ||
          location.pathname === '/admin/'
        : location.pathname === to ||
          location.pathname.startsWith(`${to}/`)
    )?.label ?? 'Admin';

  return (
    <div className="container-page grid min-h-[75vh] gap-6 py-6 lg:grid-cols-[250px_minmax(0,1fr)] lg:py-8">
      <aside className="min-w-0">
        <nav
          aria-label="Admin"
          className="overflow-hidden rounded-2xl border border-slate-200 bg-white shadow-sm lg:sticky lg:top-6"
        >
          <div className="flex items-center justify-between gap-3 border-b border-slate-100 bg-gradient-to-br from-indigo-50 to-white px-5 py-5">
            <div className="flex min-w-0 items-center gap-3">
              <div className="flex h-11 w-11 shrink-0 items-center justify-center rounded-xl bg-indigo-600 font-bold text-white shadow-md shadow-indigo-200">
                N
              </div>

              <div className="min-w-0">
                <h2 className="text-sm font-bold text-slate-900 sm:text-base">
                  Admin Workspace
                </h2>
                <p className="text-xs text-slate-500">
                  Nexus Commerce
                </p>
              </div>
            </div>

            <button
              type="button"
              aria-label={menuOpen ? 'Close admin menu' : 'Open admin menu'}
              aria-expanded={menuOpen}
              aria-controls="admin-navigation"
              onClick={() => setMenuOpen((open) => !open)}
              className="flex h-10 w-10 shrink-0 items-center justify-center rounded-xl border border-slate-200 bg-white text-slate-700 transition-colors hover:bg-indigo-50 focus-visible:outline focus-visible:outline-2 focus-visible:outline-indigo-500 lg:hidden"
            >
              {menuOpen ? (
                <svg
                  width="20"
                  height="20"
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  strokeWidth="2"
                  strokeLinecap="round"
                  aria-hidden="true"
                >
                  <path d="M5 5l14 14M19 5 5 19" />
                </svg>
              ) : (
                <svg
                  width="20"
                  height="20"
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  strokeWidth="2"
                  strokeLinecap="round"
                  aria-hidden="true"
                >
                  <path d="M4 6h16M4 12h16M4 18h16" />
                </svg>
              )}
            </button>
          </div>

          <div className="flex items-center justify-between px-5 py-3 lg:hidden">
            <span className="text-xs font-medium text-slate-500">
              Current page
            </span>
            <span className="rounded-lg bg-indigo-50 px-3 py-1 text-xs font-semibold text-indigo-700">
              {currentPage}
            </span>
          </div>

          <div
            id="admin-navigation"
            className={`${menuOpen ? 'block' : 'hidden'} border-t border-slate-100 lg:block lg:border-0`}
          >
            <ul className="flex flex-col gap-1 p-3">
              {links.map(({ to, label, icon }) => (
                <li key={to}>
                  <NavLink
                    to={to}
                    end={to === '/admin'}
                    onClick={() => setMenuOpen(false)}
                    className={({ isActive }) =>
                      [
                        'group flex items-center gap-3 rounded-xl px-4 py-3',
                        'text-sm font-medium transition-all duration-200',
                        'focus-visible:outline focus-visible:outline-2 focus-visible:outline-indigo-500',
                        isActive
                          ? 'bg-indigo-600 text-white shadow-sm'
                          : 'text-slate-600 hover:bg-indigo-50 hover:text-indigo-700',
                      ].join(' ')
                    }
                  >
                    <span className="flex h-6 w-6 shrink-0 items-center justify-center transition-transform duration-200 group-hover:scale-110">
                      <AdminIcon name={icon} />
                    </span>

                    <span>{label}</span>
                  </NavLink>
                </li>
              ))}
            </ul>
          </div>

          <div className="hidden border-t border-slate-100 p-4 lg:block">
            <div className="rounded-xl bg-slate-50 p-3">
              <p className="text-xs font-semibold text-slate-700">
                Admin Panel
              </p>
              <p className="mt-1 text-xs text-slate-500">
                Manage your store workspace
              </p>
            </div>
          </div>
        </nav>
      </aside>

      <main className="min-w-0">
        <Outlet />
      </main>
    </div>
  );
}
