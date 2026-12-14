import { type ReactNode } from "react";

export type AdminIconName =
  | "overview"
  | "products"
  | "categories"
  | "inventory"
  | "orders"
  | "customers"
  | "reviews"
  | "reports"
  | "monitoring";

export function AdminIcon({
  name,
  size = 18,
}: {
  name: AdminIconName;
  size?: number;
}) {
  const icon = {
    overview: <><rect x="3" y="3" width="7" height="7" rx="1" /><rect x="14" y="3" width="7" height="7" rx="1" /><rect x="3" y="14" width="7" height="7" rx="1" /><rect x="14" y="14" width="7" height="7" rx="1" /></>,
    products: <><path d="m12 3 8 4.5v9L12 21l-8-4.5v-9L12 3Z" /><path d="m4.5 7.8 7.5 4.3 7.5-4.3M12 12v9" /></>,
    categories: <><path d="m12 3 9 5-9 5-9-5 9-5Z" /><path d="m3 12 9 5 9-5M3 16l9 5 9-5" /></>,
    inventory: <><path d="M4 7.5 12 3l8 4.5v9L12 21l-8-4.5v-9Z" /><path d="M12 12 4 7.5M12 12l8-4.5M12 12v9M8 5l8 4.5" /></>,
    orders: <><path d="M7 4H5a2 2 0 0 0-2 2v14h18V6a2 2 0 0 0-2-2h-2" /><path d="M9 3h6v4H9zM7 12h10M7 16h7" /></>,
    customers: <><circle cx="9" cy="8" r="3.5" /><path d="M3 20v-1a6 6 0 0 1 12 0v1H3ZM16 5.5a3.5 3.5 0 0 1 0 6.8M18 14a5 5 0 0 1 3 4.6V20h-3" /></>,
    reviews: <><path d="m12 3 2.7 5.5 6.1.9-4.4 4.3 1 6.1-5.4-2.9-5.4 2.9 1-6.1-4.4-4.3 6.1-.9L12 3Z" /></>,
    reports: <><path d="M4 20V11M10 20V5M16 20v-7M22 20H2" /></>,
    monitoring: <><path d="M3 12h4l3-8 5 16 3-8h3" /></>,
  }[name];

  return (
    <svg
      aria-hidden="true"
      width={size}
      height={size}
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth="1.7"
      strokeLinecap="round"
      strokeLinejoin="round"
      className="admin-icon"
    >
      {icon}
    </svg>
  );
}

export function Table({
  head,
  children,
  empty,
}: {
  head: string[];
  children: ReactNode;
  empty?: boolean;
}) {
  return (
    <div className="card admin-table-card">
      <div className="admin-table-scroll">
        <table className="admin-table min-w-full divide-y divide-slate-200">
          <thead className="bg-slate-50">
            <tr>
              {head.map((heading) => (
                <th key={heading} className="th" scope="col">
                  {heading}
                </th>
              ))}
            </tr>
          </thead>
          <tbody className="divide-y divide-slate-100">{children}</tbody>
        </table>
      </div>
      {empty && (
        <div className="admin-empty-state">
          <span className="admin-empty-icon" aria-hidden="true">
            <AdminIcon name="overview" size={20} />
          </span>
          <p>No records to show</p>
          <span>New items will appear here when they are available.</span>
        </div>
      )}
    </div>
  );
}

export function Modal({
  title,
  onClose,
  children,
}: {
  title: string;
  onClose: () => void;
  children: ReactNode;
}) {
  return (
    <div
      className="admin-modal-backdrop"
      role="presentation"
      onMouseDown={(event) => {
        if (event.target === event.currentTarget) onClose();
      }}
      onKeyDown={(event) => event.key === "Escape" && onClose()}
    >
      <section
        className="card admin-modal"
        role="dialog"
        aria-modal="true"
        aria-label={title}
      >
        <header className="admin-modal-header">
          <h2>{title}</h2>
          <button
            aria-label="Close dialog"
            className="admin-icon-button"
            type="button"
            onClick={onClose}
          >
            ×
          </button>
        </header>
        <div className="admin-modal-body">{children}</div>
      </section>
    </div>
  );
}

export function ConfirmDialog({
  title,
  description,
  confirmLabel,
  onCancel,
  onConfirm,
}: {
  title: string;
  description: string;
  confirmLabel: string;
  onCancel: () => void;
  onConfirm: () => void;
}) {
  return (
    <div className="admin-modal-backdrop" role="presentation">
      <section
        className="card admin-modal admin-confirm-dialog"
        role="alertdialog"
        aria-modal="true"
        aria-label={title}
        onKeyDown={(event) => event.key === "Escape" && onCancel()}
      >
        <header className="admin-modal-header">
          <div>
            <p className="admin-eyebrow">Please confirm</p>
            <h2>{title}</h2>
          </div>
          <button
            aria-label="Close dialog"
            className="admin-icon-button"
            type="button"
            onClick={onCancel}
          >
            ×
          </button>
        </header>
        <div className="admin-modal-body">
          <p className="text-sm text-slate-600">{description}</p>
          <div className="admin-dialog-actions">
            <button className="btn-secondary" type="button" onClick={onCancel}>
              Keep it
            </button>
            <button className="btn-danger" type="button" onClick={onConfirm}>
              {confirmLabel}
            </button>
          </div>
        </div>
      </section>
    </div>
  );
}

export function Stat({
  label,
  value,
  hint,
  icon,
}: {
  label: string;
  value: ReactNode;
  hint?: string;
  icon?: AdminIconName;
}) {
  return (
    <div className="card admin-stat-card">
      <div className="admin-stat-top">
        <p>{label}</p>
        {icon && (
          <span className="admin-stat-icon">
            <AdminIcon name={icon} size={18} />
          </span>
        )}
      </div>
      <p className="admin-stat-value">{value}</p>
      {hint && <p className="admin-stat-hint">{hint}</p>}
    </div>
  );
}

export function BarChart({
  data,
  format,
}: {
  data: { label: string; value: number }[];
  format: (n: number) => string;
}) {
  const visibleData = data.slice(-30);
  const max = Math.max(1, ...visibleData.map((item) => item.value));
  const width = Math.max(360, visibleData.length * 24);
  const chartHeight = 142;

  if (visibleData.length === 0) {
    return (
      <div className="admin-chart-empty">
        Revenue data will appear here once orders are recorded.
      </div>
    );
  }

  return (
    <div className="admin-chart-scroll">
      <svg
        role="img"
        aria-label="Daily revenue chart"
        viewBox={"0 0 " + width + " 190"}
        className="admin-bar-chart"
        style={{ minWidth: width }}
      >
        {[0, 1, 2, 3].map((line) => {
          const y = 12 + line * (chartHeight / 3);
          return (
            <line
              key={line}
              x1="0"
              y1={y}
              x2={width}
              y2={y}
              className="admin-chart-grid-line"
            />
          );
        })}
        {visibleData.map((item, index) => {
          const height = item.value > 0
            ? Math.max(3, (item.value / max) * chartHeight)
            : 0;
          const x = index * 24 + 5;
          return (
            <g key={item.label}>
              <title>{item.label + ": " + format(item.value)}</title>
              <rect
                x={x}
                y={154 - height}
                width="14"
                height={height}
                rx="4"
                className="admin-chart-bar"
              />
              {(index % Math.max(1, Math.ceil(visibleData.length / 8)) === 0) && (
                <text
                  x={x + 7}
                  y="177"
                  textAnchor="middle"
                  className="admin-chart-label"
                >
                  {item.label.slice(5)}
                </text>
              )}
            </g>
          );
        })}
      </svg>
    </div>
  );
}
