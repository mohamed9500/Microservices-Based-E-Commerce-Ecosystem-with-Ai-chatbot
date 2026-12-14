import { useState } from "react";
import { NavLink, Outlet } from "react-router-dom";
import { AdminIcon, type AdminIconName } from "./shared";

const links: { to: string; label: string; icon: AdminIconName }[] = [
  { to: "/admin", label: "Overview", icon: "overview" },
  { to: "/admin/products", label: "Products", icon: "products" },
  { to: "/admin/categories", label: "Categories", icon: "categories" },
  { to: "/admin/inventory", label: "Inventory & stock", icon: "inventory" },
  { to: "/admin/orders", label: "Orders", icon: "orders" },
  { to: "/admin/customers", label: "Customers & users", icon: "customers" },
  { to: "/admin/reviews", label: "Reviews", icon: "reviews" },
  { to: "/admin/reports", label: "Sales reports", icon: "reports" },
  { to: "/admin/monitoring", label: "Monitoring", icon: "monitoring" },
];

export function AdminLayout() {
  const [mobileNavOpen, setMobileNavOpen] = useState(false);

  return (
    <div className="admin-shell container-page">
      <div className="admin-workspace-heading">
        <div>
          <p className="admin-eyebrow">Nexus Commerce</p>
          <p className="admin-workspace-title">Commerce workspace</p>
        </div>
        <button
          className="admin-mobile-nav-toggle"
          type="button"
          aria-expanded={mobileNavOpen}
          aria-controls="admin-navigation"
          onClick={() => setMobileNavOpen((open) => !open)}
        >
          <AdminIcon name="overview" size={17} />
          <span>{mobileNavOpen ? "Hide sections" : "Admin sections"}</span>
          <span aria-hidden="true">{mobileNavOpen ? "−" : "+"}</span>
        </button>
      </div>

      <div className="admin-layout">
        <aside
          id="admin-navigation"
          className={"admin-sidebar" + (mobileNavOpen ? " is-open" : "")}
        >
          <div className="admin-sidebar-brand">
            <span className="admin-brand-mark" aria-hidden="true">N</span>
            <span>
              <strong>Nexus</strong>
              <small>ADMINISTRATION</small>
            </span>
          </div>
          <nav aria-label="Admin sections">
            <p className="admin-nav-heading">Workspace</p>
            <ul className="admin-nav-list">
              {links.map(({ to, label, icon }) => (
                <li key={to}>
                  <NavLink
                    to={to}
                    end={to === "/admin"}
                    onClick={() => setMobileNavOpen(false)}
                    className={({ isActive }) =>
                      "admin-nav-link" + (isActive ? " is-active" : "")
                    }
                  >
                    <AdminIcon name={icon} size={18} />
                    <span>{label}</span>
                    {to === "/admin" && (
                      <span className="admin-nav-current" aria-hidden="true" />
                    )}
                  </NavLink>
                </li>
              ))}
            </ul>
          </nav>
          <div className="admin-sidebar-footer">
            <span className="admin-live-dot" aria-hidden="true" />
            <span>Connected workspace</span>
          </div>
        </aside>

        <main className="admin-content">
          <Outlet />
        </main>
      </div>
    </div>
  );
}
