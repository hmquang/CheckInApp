import { $, api, run, esc, hhmm, STATUS, photos, requireRole, toast } from '/common.js';

let orders = [], drivers = [], filter = null, editing = null;
const today = () => new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Ho_Chi_Minh' }).format(new Date());
// Giờ Việt Nam cố định +07:00, không phụ thuộc múi giờ của máy đang dùng
const vn = local => new Date(local + ':00+07:00').toISOString();
const toInput = iso => new Date(new Date(iso).getTime() + 7 * 36e5).toISOString().slice(0, 16);

async function load() {
  const from = new Date($('#date').value + 'T00:00:00+07:00');
  const q = new URLSearchParams({ from: from.toISOString(), to: new Date(+from + 864e5).toISOString() });
  [orders, drivers] = await Promise.all([api('/admin/orders?' + q), api('/admin/drivers')]);
  render();
}

function render() {
  $('#stats').innerHTML = Object.entries(STATUS).map(([k, label]) =>
    `<button data-filter="${k}" class="${filter === k ? 'on' : ''}"><b>${orders.filter(o => o.status === k).length}</b>${label}</button>`).join('');
  const shown = orders.filter(o => !filter || o.status === filter);
  // Không vẽ lại khi người dùng đang mở ô chọn tài xế
  if (document.activeElement?.tagName === 'SELECT') return;
  const open = new Set([...document.querySelectorAll('details[open]')].map(d => d.dataset.id));
  $('#list').innerHTML = shown.map(o => card(o, open.has(o.id))).join('') || '<p class="muted">Chưa có đơn nào trong ngày này.</p>';
}

function card(o, isOpen) {
  const d = o.details, driver = drivers.find(x => x.id === o.driverId);
  const editable = ['New', 'Assigned', 'Accepted'].includes(o.status);
  const late = ['New', 'Assigned', 'Accepted'].includes(o.status) && new Date(d.pickupAt) - Date.now() < 36e5;
  const options = drivers.filter(x => x.active || x.id === o.driverId)
    .map(x => `<option value="${x.id}" ${x.id === o.driverId ? 'selected' : ''}>${esc(x.name)}</option>`).join('');
  return `<article class="card" data-id="${o.id}">
    <div class="row between">
      <div class="row"><span class="time">${hhmm(d.pickupAt)}</span><b>${esc(d.customerName)}</b><span class="muted">${esc(o.code)} · ${esc(d.vehicleType)} ${d.flightNo ? '· ✈ ' + esc(d.flightNo) : ''}</span></div>
      <div class="row">${late ? '<span class="badge Cancelled">Sắp/quá giờ, chưa check in</span>' : ''}<span class="badge ${o.status}">${STATUS[o.status]}</span></div>
    </div>
    <div class="route"><div>${esc(d.pickupPlace)}</div><div>${esc(d.dropoffPlace)}</div></div>
    ${d.note ? `<div class="muted">Ghi chú: ${esc(d.note)}</div>` : ''}
    <div class="row">
      ${editable ? `<select class="inline" data-assign><option value="">— Giao cho tài xế —</option>${options}</select>
        <button data-edit>Sửa</button>` : `<span>Tài xế: <b>${esc(driver?.name ?? '—')}</b></span>`}
      ${editable || o.status === 'CheckedIn' ? '<button class="danger" data-cancel>Hủy đơn</button>' : ''}
    </div>
    ${photos(o)}
    <details data-id="${o.id}" ${isOpen ? 'open' : ''}><summary class="muted">Lịch sử</summary><ol class="log">${o.history.map(h =>
      `<li>${hhmm(h.at)} — ${esc(h.actorName)}: ${esc(h.action)} ${h.note ? '(' + esc(h.note) + ')' : ''}
       ${h.location ? `<a target="_blank" rel="noopener" href="https://maps.google.com/?q=${+h.location.latitude},${+h.location.longitude}">vị trí</a>` : ''}</li>`).join('')}</ol></details>
  </article>`;
}

function renderDrivers() {
  $('#driverList').innerHTML = drivers.map(d => `<div class="row between card" data-id="${d.id}">
    <span><b>${esc(d.name)}</b> <span class="muted">${esc(d.phone)}${d.active ? '' : ' · đã khóa'}</span></span>
    <span class="row"><button data-password>Đổi mật khẩu</button><button data-toggle>${d.active ? 'Khóa' : 'Mở khóa'}</button></span></div>`).join('')
    || '<p class="muted">Chưa có tài xế.</p>';
}

function openOrder(o) {
  editing = o?.id ?? null;
  const f = $('#orderForm');
  f.reset();
  $('#orderTitle').textContent = o ? 'Sửa đơn ' + o.code : 'Thêm đơn mới';
  if (o) for (const [k, v] of Object.entries(o.details)) f.elements[k].value = k === 'pickupAt' ? toInput(v) : v;
  else f.elements.pickupAt.value = $('#date').value + 'T12:00';
  $('#orderDlg').showModal();
}

$('#orderForm').onsubmit = e => { e.preventDefault(); run(async () => {
  const body = Object.fromEntries(new FormData(e.target));
  const date = body.pickupAt.slice(0, 10);
  body.pickupAt = vn(body.pickupAt);
  await api(editing ? '/admin/orders/' + editing : '/admin/orders', { method: editing ? 'PUT' : 'POST', body });
  $('#orderDlg').close();
  $('#date').value = date;
  await load();
  toast('Đã lưu đơn');
}); };

$('#driverForm').onsubmit = e => { e.preventDefault(); run(async () => {
  await api('/admin/drivers', { method: 'POST', body: Object.fromEntries(new FormData(e.target)) });
  e.target.reset(); await load(); renderDrivers();
}); };

$('#driverList').onclick = e => run(async () => {
  const id = e.target.closest('[data-id]')?.dataset.id;
  if (e.target.matches('[data-toggle]'))
    await api(`/admin/drivers/${id}/active`, { method: 'PUT', body: { active: !drivers.find(d => d.id === id).active } });
  else if (e.target.matches('[data-password]')) {
    const password = prompt('Mật khẩu mới (≥ 6 ký tự)');
    if (!password) return;
    await api(`/admin/drivers/${id}/password`, { method: 'PUT', body: { password } });
    toast('Đã đổi mật khẩu');
  } else return;
  await load(); renderDrivers();
});

$('#list').onchange = e => run(async () => {
  if (!e.target.matches('[data-assign]') || !e.target.value) return;
  const id = e.target.closest('[data-id]').dataset.id;
  e.target.blur();
  try { await api(`/admin/orders/${id}/assign`, { method: 'POST', body: { driverId: e.target.value } }); toast('Đã giao đơn'); }
  finally { await load(); }
});

$('#list').onclick = e => run(async () => {
  const id = e.target.closest('[data-id]')?.dataset.id;
  if (e.target.matches('[data-edit]')) openOrder(orders.find(o => o.id === id));
  if (e.target.matches('[data-cancel]')) {
    const reason = prompt('Lý do hủy đơn?');
    if (reason === null) return;
    await api(`/admin/orders/${id}/cancel`, { method: 'POST', body: { reason } });
    await load();
  }
});

$('#stats').onclick = e => { const b = e.target.closest('[data-filter]'); if (b) { filter = filter === b.dataset.filter ? null : b.dataset.filter; render(); } };
$('#add').onclick = () => openOrder();
$('#drivers').onclick = () => { renderDrivers(); $('#driverDlg').showModal(); };
document.querySelectorAll('[data-close]').forEach(b => b.onclick = () => b.closest('dialog').close());
const shift = n => { $('#date').value = new Date(Date.parse($('#date').value) + n * 864e5).toISOString().slice(0, 10); run(load); };
$('#prev').onclick = () => shift(-1);
$('#next').onclick = () => shift(1);
$('#date').onchange = () => run(load);

await requireRole('Admin');
$('#date').value = today();
await run(load);
setInterval(() => { if (!document.querySelector('dialog[open]')) run(load); }, 20000);
