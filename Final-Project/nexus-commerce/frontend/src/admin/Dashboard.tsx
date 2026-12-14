import { Link } from "react-router-dom";
import { ErrorState, PageTitle, Spinner, StatusPill } from "../components/Ui";
import { api, qs } from "../lib/api";
import { money, shortDate, shortId } from "../lib/format";
import { useAsync } from "../lib/hooks";
import type { AdminStock, Order, OrderStats, Paged, Product, User } from "../lib/types";
import { AdminIcon, BarChart, Stat } from "./shared";

export default function Dashboard() {
  const dashboard = useAsync(async (signal) => {
    const [stats, accounts, products, lowStock, recentOrders] = await Promise.all([
      api<OrderStats>("/api/admin/orders/stats?days=30", { signal }),
      api<Paged<User>>("/api/admin/users?pageSize=1", { signal }),
      api<Paged<Product>>("/api/products?includeInactive=true&pageSize=1", { signal }),
      api<Paged<AdminStock>>(
        "/api/admin/inventory" + qs({ lowOnly: true, pageSize: 6 }),
        { signal },
      ),
      api<Paged<Order>>("/api/admin/orders" + qs({ page: 1, pageSize: 6 }), { signal }),
    ]);

    const productIds = lowStock.items.map((stock) => stock.productId).join(",");
    const lowStockProducts = productIds
      ? await api<Product[]>("/api/products/by-ids" + qs({ ids: productIds }), { signal })
      : [];

    return {
      stats,
      accountCount: accounts.totalCount,
      productCount: products.totalCount,
      lowStock,
      lowStockNames: Object.fromEntries(lowStockProducts.map((product) => [product.id, product.name])) as Record<string, string>,
      recentOrders: recentOrders.items,
    };
  }, []);

  if (dashboard.loading) return <Spinner label="Loading dashboard data…" />;
  if (dashboard.error || !dashboard.data) {
    return (
      <ErrorState
        message={dashboard.error ?? "Dashboard data could not be loaded."}
        onRetry={dashboard.reload}
      />
    );
  }

  const { stats, accountCount, productCount, lowStock, lowStockNames, recentOrders } = dashboard.data;
  const pendingOrders =
    (stats.byStatus.Pending ?? 0) + (stats.byStatus.AwaitingPayment ?? 0);

  return (
    <div className="admin-dashboard">
      <PageTitle sub="A live view of orders, catalog performance, and stock from your commerce services.">
        Dashboard overview
      </PageTitle>

      <section className="admin-stat-grid" aria-label="Commerce summary">
        <Stat
          label="Revenue"
          value={money(stats.revenue)}
          hint="Confirmed, shipped, and delivered orders"
          icon="reports"
        />
        <Stat
          label="Collected"
          value={money(stats.collectedRevenue)}
          hint="Payments received, including collected cash"
          icon="orders"
        />
        <Stat
          label="Total orders"
          value={stats.totalOrders}
          hint="All order statuses"
          icon="orders"
        />
        <Stat
          label="Pending orders"
          value={pendingOrders}
          hint="Pending or awaiting payment"
          icon="monitoring"
        />
        <Stat
          label="Products"
          value={productCount}
          hint="Active and inactive catalog items"
          icon="products"
        />
        <Stat
          label="Accounts"
          value={accountCount}
          hint="Customer and administrator accounts"
          icon="customers"
        />
        <Stat
          label="Awaiting collection"
          value={money(stats.awaitingCollection)}
          hint="Cash-on-delivery money still outstanding"
          icon="inventory"
        />
        <Stat
          label="Stock alerts"
          value={lowStock.totalCount}
          hint="Products low or out of stock"
          icon="categories"
        />
      </section>

      <div className="admin-dashboard-grid">
        <section className="card admin-panel admin-sales-panel">
          <div className="admin-panel-heading">
            <div>
              <p className="admin-eyebrow">Last 30 days</p>
              <h2>Sales performance</h2>
            </div>
            <Link className="admin-text-link" to="/admin/reports">
              View report <span aria-hidden="true">→</span>
            </Link>
          </div>
          <BarChart
            data={stats.daily.map((day) => ({ label: day.date, value: day.revenue }))}
            format={(amount) => money(amount)}
          />
        </section>

        <section className="card admin-panel">
          <div className="admin-panel-heading">
            <div>
              <p className="admin-eyebrow">By units sold</p>
              <h2>Top products</h2>
            </div>
            <AdminIcon name="products" size={19} />
          </div>
          {stats.topProducts.length === 0 ? (
            <div className="admin-inline-empty">No product sales in this period.</div>
          ) : (
            <ol className="admin-top-products">
              {stats.topProducts.slice(0, 5).map((product, index) => (
                <li key={product.productId}>
                  <span className="admin-rank">{String(index + 1).padStart(2, "0")}</span>
                  <span className="admin-product-name">{product.name}</span>
                  <span className="admin-product-sales">
                    <strong>{product.quantity}</strong>
                    <small>{money(product.revenue)}</small>
                  </span>
                </li>
              ))}
            </ol>
          )}
        </section>

        <section className="card admin-panel admin-wide-panel">
          <div className="admin-panel-heading">
            <div>
              <p className="admin-eyebrow">Latest orders</p>
              <h2>Recent orders</h2>
            </div>
            <Link className="admin-text-link" to="/admin/orders">
              All orders <span aria-hidden="true">→</span>
            </Link>
          </div>
          {recentOrders.length === 0 ? (
            <div className="admin-inline-empty">No orders have been placed yet.</div>
          ) : (
            <div className="admin-recent-orders">
              <div className="admin-recent-order-head">
                <span>Order</span><span>Customer</span><span>Date</span><span>Total</span><span>Status</span>
              </div>
              {recentOrders.map((order: Order) => (
                <div className="admin-recent-order" key={order.id}>
                  <span className="admin-order-id">#{shortId(order.id)}</span>
                  <span>
                    <strong>{order.customerName || "Customer"}</strong>
                    <small>{order.userEmail}</small>
                  </span>
                  <span>{shortDate(order.createdAtUtc)}</span>
                  <strong>{money(order.total, order.currency)}</strong>
                  <StatusPill status={order.status} />
                </div>
              ))}
            </div>
          )}
        </section>

        <section className="card admin-panel">
          <div className="admin-panel-heading">
            <div>
              <p className="admin-eyebrow">Needs attention</p>
              <h2>Inventory alerts</h2>
            </div>
            <Link className="admin-text-link" to="/admin/inventory">
              Manage stock <span aria-hidden="true">→</span>
            </Link>
          </div>
          {lowStock.items.length === 0 ? (
            <div className="admin-inline-empty">No low-stock products reported.</div>
          ) : (
            <ul className="admin-stock-alerts">
              {lowStock.items.map((stock) => (
                <li key={stock.productId}>
                  <span className="admin-stock-icon"><AdminIcon name="inventory" size={17} /></span>
                  <span className="admin-product-name">
                    {lowStockNames[stock.productId] ?? stock.productId.slice(0, 8)}
                  </span>
                  <span className={stock.available <= 0 ? "admin-stock-count is-empty" : "admin-stock-count"}>
                    {stock.available <= 0 ? "Out of stock" : stock.available + " available"}
                  </span>
                </li>
              ))}
            </ul>
          )}
          {lowStock.totalCount > lowStock.items.length && (
            <Link className="admin-text-link admin-alert-link" to="/admin/inventory">
              View all {lowStock.totalCount} alerts
            </Link>
          )}
        </section>
      </div>
    </div>
  );
}
