import { useState } from 'react';
import { ErrorState, PageTitle, Spinner } from '../components/Ui';
import { api, ApiError } from '../lib/api';
import { useAsync } from '../lib/hooks';
import type { Category } from '../lib/types';
import { toast } from '../store/toast';
import { Modal, Table } from './shared';

type Form = { id?: string; name: string; description: string; imageUrl: string; sortOrder: number };

export default function CategoriesAdmin() {
  const list = useAsync((signal) => api<Category[]>('/api/categories', { signal }), []);
  const [form, setForm] = useState<Form | null>(null);
  const [err, setErr] = useState('');

  const save = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!form) return;
    const { id, ...body } = form;
    try {
      await api(id ? `/api/categories/${id}` : '/api/categories', { method: id ? 'PUT' : 'POST', body: { ...body, sortOrder: Number(body.sortOrder), imageUrl: body.imageUrl || null } });
      toast.success('Category saved.'); setForm(null); list.reload();
    } catch (ex) { setErr(ex instanceof ApiError ? ex.message : 'Save failed.'); }
  };
  const remove = async (c: Category) => {
    if (!confirm(`Delete category "${c.name}"?`)) return;
    try { await api(`/api/categories/${c.id}`, { method: 'DELETE' }); toast.success('Category deleted.'); list.reload(); }
    catch (ex) { toast.error(ex instanceof ApiError ? ex.message : 'Failed.'); }
  };
  const editCategory = (c: Category) => {
    setErr('');
    setForm({
      id: c.id,
      name: c.name,
      description: c.description ?? '',
      imageUrl: c.imageUrl ?? '',
      sortOrder: c.sortOrder,
    });
  };
  return (
    <>
      <PageTitle>Categories</PageTitle>
      <button className="btn-primary mb-5 w-full sm:w-auto" onClick={() => { setErr(''); setForm({ name: '', description: '', imageUrl: '', sortOrder: (list.data?.length ?? 0) + 1 }); }}>New category</button>
      {list.loading ? <Spinner /> : list.error ? <ErrorState message={list.error} onRetry={list.reload} /> : (
        
<>
  {/* Mobile category cards */}
  <div className="grid gap-4 md:hidden">
    {list.data!.length === 0 && (
      <div className="rounded-2xl border border-slate-200 bg-white p-6 text-center text-sm text-slate-500">
        No categories found.
      </div>
    )}

    {list.data!.map((c) => (
      <article
        key={c.id}
        className="min-w-0 overflow-hidden rounded-2xl border border-slate-200 bg-white p-4 shadow-sm transition-shadow duration-200 hover:shadow-md"
      >
        <div className="flex min-w-0 items-start gap-3">
          <div className="flex h-20 w-20 shrink-0 items-center justify-center overflow-hidden rounded-xl bg-indigo-50">
            {c.imageUrl ? (
              <img
                src={c.imageUrl}
                alt=""
                className="h-full w-full object-cover"
              />
            ) : (
              <svg
                width="30"
                height="30"
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                strokeWidth="1.8"
                aria-hidden="true"
                className="text-indigo-600"
              >
                <rect x="3" y="3" width="7" height="7" rx="1" />
                <rect x="14" y="3" width="7" height="7" rx="1" />
                <rect x="3" y="14" width="7" height="7" rx="1" />
                <rect x="14" y="14" width="7" height="7" rx="1" />
              </svg>
            )}
          </div>

          
<div className="flex min-w-0 flex-1 flex-col items-start gap-2">
  <h3 className="w-full break-words text-sm font-bold leading-relaxed text-slate-900">
    {c.name}
  </h3>

  <p className="w-full break-all text-xs leading-5 text-slate-500">
    {c.slug}
  </p>

  <span className="inline-flex max-w-full rounded-lg bg-indigo-50 px-2.5 py-1 text-xs font-semibold text-indigo-700">
    Sort order: {c.sortOrder}
  </span>
</div>

        </div>

        {c.description && (
          <p className="mt-3 break-words text-xs leading-5 text-slate-500">
            {c.description}
          </p>
        )}

        <div className="mt-4 grid grid-cols-2 gap-2 border-t border-slate-100 pt-4">
          <button
            type="button"
            onClick={() => editCategory(c)}
            className="min-w-0 rounded-xl bg-indigo-600 px-3 py-2.5 text-sm font-semibold text-white transition-colors hover:bg-indigo-700"
          >
            Edit category
          </button>

          <button
            type="button"
            onClick={() => remove(c)}
            className="min-w-0 rounded-xl border border-red-200 bg-red-50 px-3 py-2.5 text-sm font-semibold text-red-700 transition-colors hover:bg-red-100"
          >
            Delete
          </button>
        </div>
      </article>
    ))}
  </div>

  {/* Desktop categories table */}
  <div className="hidden min-w-0 md:block">
    <Table
      head={['Name', 'Slug', 'Order', '']}
      empty={list.data!.length === 0}
    >
      {list.data!.map((c) => (
        <tr key={c.id}>
          <td className="td font-medium">
            {c.name}
          </td>

          <td className="td">
            {c.slug}
          </td>

          <td className="td">
            {c.sortOrder}
          </td>

          <td className="td whitespace-nowrap">
            <button
              type="button"
              className="me-3 text-brand-700 hover:underline"
              onClick={() => editCategory(c)}
            >
              Edit
            </button>

            <button
              type="button"
              className="text-red-600 hover:underline"
              onClick={() => remove(c)}
            >
              Delete
            </button>
          </td>
        </tr>
      ))}
    </Table>
  </div>
</>

      )}
      {form && (
        <Modal title={form.id ? 'Edit category' : 'New category'} onClose={() => setForm(null)}>
          <form onSubmit={save} className="space-y-3">
            <label className="block text-sm">Name<input className="input mt-1" required minLength={2} value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} /></label>
            <label className="block text-sm">Description<input className="input mt-1" value={form.description} onChange={(e) => setForm({ ...form, description: e.target.value })} /></label>
            <label className="block text-sm">Image URL<input className="input mt-1" value={form.imageUrl} onChange={(e) => setForm({ ...form, imageUrl: e.target.value })} /></label>
            <label className="block text-sm">Sort order<input className="input mt-1" type="number" min={0} value={form.sortOrder} onChange={(e) => setForm({ ...form, sortOrder: Number(e.target.value) })} /></label>
            {err && <p role="alert" className="text-sm text-red-600">{err}</p>}
            <div className="flex justify-end gap-3"><button type="button" className="btn-secondary" onClick={() => setForm(null)}>Cancel</button><button className="btn-primary">Save</button></div>
          </form>
        </Modal>
      )}
    </>
  );
}
