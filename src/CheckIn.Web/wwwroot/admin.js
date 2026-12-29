import { $, api, run, esc, hhmm, STATUS, STATUS_ORDER, TYPES, photos, requirePermission, can, PERM, toast } from '/common.js';

let orders = [], drivers = [], companies = [], roles = [], orderStatuses = [], orderTypes = [], filter = null, editing = null, editingCompany = null, editingRole = null;
const today = () => new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Ho_Chi_Minh' }).format(new Date());
// Giờ Việt Nam cố định +07:00, không phụ thuộc múi giờ của máy đang dùng
const vn = local => new Date(local + ':00+07:00').toISOString();
const toInput = iso => new Date(new Date(iso).getTime() + 7 * 36e5).toISOString().slice(0, 16);
const ACCOUNT_STATUS = { Active: 'Đang hoạt động', Inactive: 'Không hoạt động', Blocked: 'Đã bị chặn', Left: 'Ra khỏi nhóm' };

async function load() {
  const from = new Date($('#date').value + 'T00:00:00+07:00');
  const q = new URLSearchParams({ from: from.toISOString(), to: new Date(+from + 864e5).toISOString() });
  // Thiếu quyền thì phần đó không tải, không làm hỏng cả trang
  const [o, d, c, r, t] = await Promise.all([
    api('/admin/orders?' + q).catch(() => []),
    api('/admin/drivers').catch(() => []),
    api('/admin/companies').catch(() => []),
    api('/admin/roles').catch(() => []),
    api('/order-types').catch(() => [])
  ]);
  orders = o; drivers = d; companies = c; roles = r; orderTypes = t;
  render();
}

function render() {
  $('#stats').innerHTML = STATUS_ORDER.map(k =>
    `<button data-filter="${k}" class="${filter === k ? 'on' : ''}"><b>${orders.filter(o => o.status === k).length}</b>${STATUS[k] || k}</button>`).join('');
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
  // Chỉ tài xế đang hoạt động và có quyền nhận đơn mới được giao đơn
  const options = drivers.filter(x => x.canTakeOrder || x.id === o.driverId)
    .map(x => `<option value="${x.id}" ${x.id === o.driverId ? 'selected' : ''}>${esc(x.name)}</option>`).join('');
  const canAssign = editable && can(PERM.orderAssign), canEdit = editable && can(PERM.orderEdit);
  return `<article class="card" data-id="${o.id}">
    <div class="row between">
      <div class="row"><span class="time">${hhmm(d.pickupAt)}</span><b>${esc(d.customerName)}</b><span class="muted">${esc(o.code)} · ${esc(d.vehicleType)}${d.type ? ' · ' + esc(TYPES[d.type] || d.type) : ''} ${d.flightNo ? '· ✈ ' + esc(d.flightNo) : ''}</span></div>
      <div class="row">${late ? '<span class="badge Cancelled">Sắp/quá giờ, chưa check in</span>' : ''}<span class="badge ${o.status}">${STATUS[o.status]}</span></div>
    </div>
    <div class="route"><div>${esc(d.pickupPlace)}</div><div>${esc(d.dropoffPlace)}</div></div>
    ${d.note ? `<div class="muted">Ghi chú: ${esc(d.note)}</div>` : ''}
    <div class="row">
      ${canAssign ? `<select class="inline" data-assign><option value="">— Giao cho tài xế —</option>${options}</select>` : ''}
      ${canEdit ? '<button data-edit>Sửa</button>' : ''}
      ${!canAssign && !canEdit ? `<span>Tài xế: <b>${esc(driver?.name ?? '—')}</b>${driver && driver.status !== 'Active' ? ' <span class="muted">(' + esc(ACCOUNT_STATUS[driver.status]) + ')</span>' : ''}</span>` : ''}
      ${editable && can(PERM.orderCancel) ? '<button class="danger" data-cancel>Hủy đơn</button>' : ''}
    </div>
    ${photos(o)}
    <details data-id="${o.id}" ${isOpen ? 'open' : ''}><summary class="muted">Lịch sử</summary><ol class="log">${o.history.map(h =>
      `<li>${hhmm(h.at)} — ${esc(h.actorName)}: ${esc(h.action)} ${h.note ? '(' + esc(h.note) + ')' : ''}
       ${h.location ? `<a target="_blank" rel="noopener" href="https://maps.google.com/?q=${+h.location.latitude},${+h.location.longitude}">vị trí</a>` : ''}</li>`).join('')}</ol></details>
  </article>`;
}

const companyOptions = id => companies.map(c => `<option value="${c.id}" ${c.id === id ? 'selected' : ''}>${esc(c.name)}</option>`).join('');
const statusOptions = s => Object.entries(ACCOUNT_STATUS)
  .map(([k, label]) => `<option value="${k}" ${k === s ? 'selected' : ''}>${label}</option>`).join('');
// Vai trò dành cho tài khoản nhân viên: không phải vai trò quản lý
const staffRoles = () => roles.filter(r => !(r.permissions ?? []).includes(PERM.pageAdmin));

function renderDrivers() {
  $('#driverList').innerHTML = drivers.map(d => `<div class="row between card" data-id="${d.id}">
    <span><b>${esc(d.name)}</b> <span class="muted">${esc(d.phone)} · ${esc(d.roleName || '')} · ${esc(d.companyName || '')}</span></span>
    <span class="row"><select class="inline" data-status>${statusOptions(d.status)}</select>
      <select class="inline" data-company>${companyOptions(d.companyId)}</select>
      <button data-password>Đổi mật khẩu</button></span></div>`).join('')
    || '<p class="muted">Chưa có tài khoản nhân viên.</p>';
}

function renderCompanies() {
  $('#companyList').innerHTML = companies.map(c => `<div class="row between card" data-id="${c.id}">
    <span><b>${esc(c.name)}</b> <span class="muted">${esc(c.code)}${c.mst ? ' · MST ' + esc(c.mst) : ''}${c.address ? ' · ' + esc(c.address) : ''}</span></span>
    <span class="row"><button data-edit>Sửa</button><button class="danger" data-delete>Xóa</button></span></div>`).join('')
    || '<p class="muted">Chưa có công ty nào.</p>';
}

function renderOrderStatuses() {
  $('#statusList').innerHTML = orderStatuses.map(s => `<div class="row between card" data-code="${esc(s.code)}">
    <span><b>${esc(s.name)}</b> <span class="muted">${esc(s.code)}${s.description ? ' · ' + esc(s.description) : ''}</span></span>
    <span class="row"><button data-rename>Đổi tên</button></span></div>`).join('')
    || '<p class="muted">Chưa có trạng thái đơn nào.</p>';
}

function renderOrderTypes() {
  $('#typeList').innerHTML = orderTypes.map(t => `<div class="row between card" data-id="${t.id}">
    <span><b>${esc(t.name)}</b> <span class="muted">${esc(t.code)}${t.description ? ' · ' + esc(t.description) : ''}</span></span>
    <span class="row"><button data-rename>Đổi tên</button><button class="danger" data-delete>Xóa</button></span></div>`).join('')
    || '<p class="muted">Chưa có loại đơn nào.</p>';
}

function renderRoles() {
  $('#roleList').innerHTML = roles.map(r => `<div class="row between card" data-id="${r.id}">
    <span><b>${esc(r.name)}</b> <span class="muted">${esc(r.code)} · ${(r.permissions ?? []).length} quyền</span></span>
    <span class="row"><button data-perm>Quyền</button>${can(PERM.roleManage) ? '<button class="danger" data-delete>Xóa</button>' : ''}</span></div>`).join('')
    || '<p class="muted">Chưa có vai trò nào.</p>';
}

function openOrder(o) {
  editing = o?.id ?? null;
  const f = $('#orderForm');
  f.reset();
  f.elements.namedItem('type').innerHTML = orderTypes.map(t => `<option value="${esc(t.code)}">${esc(t.name)}</option>`).join('');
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
  if (e.target.matches('[data-password]')) {
    const password = prompt('Mật khẩu mới (≥ 6 ký tự)');
    if (!password) return;
    await api(`/admin/drivers/${id}/password`, { method: 'PUT', body: { password } });
    toast('Đã đổi mật khẩu');
  } else return;
  await load(); renderDrivers();
});

// Đổi trạng thái hoặc công ty cho nhân viên ngay trên danh sách
$('#driverList').onchange = e => run(async () => {
  const id = e.target.closest('[data-id]')?.dataset.id;
  if (e.target.matches('[data-status]') && e.target.value) {
    await api(`/admin/drivers/${id}/status`, { method: 'PUT', body: { status: e.target.value } });
    toast('Đã đổi trạng thái');
  } else if (e.target.matches('[data-company]') && e.target.value) {
    await api(`/admin/drivers/${id}/company`, { method: 'PUT', body: { companyId: e.target.value } });
    toast('Đã đổi công ty');
  } else return;
  await load(); renderDrivers();
});

$('#companyForm').onsubmit = e => { e.preventDefault(); run(async () => {
  const body = Object.fromEntries(new FormData(e.target));
  if (editingCompany) await api('/admin/companies/' + editingCompany, { method: 'PUT', body });
  else await api('/admin/companies', { method: 'POST', body });
  e.target.reset();
  editingCompany = null;
  $('#companyForm').querySelector('button').textContent = 'Lưu công ty';
  await load(); renderCompanies();
  toast('Đã lưu công ty');
}); };

$('#companyList').onclick = e => run(async () => {
  const id = e.target.closest('[data-id]')?.dataset.id;
  const company = companies.find(c => c.id === id);
  if (!company) return;
  if (e.target.matches('[data-edit]')) {
    editingCompany = id;
    const f = $('#companyForm');
    const set = (n, v) => { f.elements.namedItem(n).value = v; };
    set('code', company.code); set('name', company.name); set('mst', company.mst); set('address', company.address);
    f.querySelector('button').textContent = 'Cập nhật công ty';
  } else if (e.target.matches('[data-delete]')) {
    if (!confirm('Xóa công ty "' + company.name + '"?')) return;
    await api('/admin/companies/' + id, { method: 'DELETE' });
    if (editingCompany === id) {
      editingCompany = null;
      $('#companyForm').reset();
      $('#companyForm').querySelector('button').textContent = 'Lưu công ty';
    }
    await load(); renderCompanies();
  } else return;
});

$('#roleForm').onsubmit = e => { e.preventDefault(); run(async () => {
  await api('/admin/roles', { method: 'POST', body: Object.fromEntries(new FormData(e.target)) });
  e.target.reset();
  await load(); renderRoles();
  toast('Đã thêm vai trò');
}); };

$('#roleList').onclick = e => run(async () => {
  const id = e.target.closest('[data-id]')?.dataset.id;
  const role = roles.find(r => r.id === id);
  if (!role) return;
  if (e.target.matches('[data-perm]')) {
    editingRole = role;
    const [mine, all] = await Promise.all([
      api(`/admin/roles/${role.id}/permissions`),
      api('/admin/permissions')
    ]);
    const owned = new Set(mine.map(p => p.code));
    $('#permTitle').textContent = 'Quyền của vai trò ' + role.name;
    $('#permList').innerHTML = all.map(p => `<label class="row" style="margin:0 0 6px">
      <input type="checkbox" style="width:auto" value="${esc(p.code)}" ${owned.has(p.code) ? 'checked' : ''}>
      <span>${esc(p.name)} <span class="muted">${esc(p.code)}</span></span></label>`).join('');
    $('#permBox').hidden = false;
    $('#permSave').hidden = !can(PERM.roleManage);
  } else if (e.target.matches('[data-delete]')) {
    if (!confirm('Xóa vai trò "' + role.name + '"?')) return;
    await api('/admin/roles/' + id, { method: 'DELETE' });
    if (editingRole?.id === id) { editingRole = null; $('#permBox').hidden = true; }
    await load(); renderRoles();
  } else return;
});

$('#permSave').onclick = () => run(async () => {
  const codes = [...$('#permList').querySelectorAll('input:checked')].map(i => i.value);
  await api(`/admin/roles/${editingRole.id}/permissions`, { method: 'PUT', body: { codes } });
  await load(); renderRoles();
  toast('Đã lưu quyền');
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
$('#drivers').onclick = () => {
  if (!companies.length) { toast('Chưa có công ty. Hãy tạo công ty trước.'); $('#companyDlg').showModal(); return; }
  const list = staffRoles();
  if (!list.length) { toast('Chưa có vai trò nhân viên. Hãy tạo vai trò trước.'); $('#roleDlg').showModal(); return; }
  const f = $('#driverForm');
  f.elements.namedItem('roleId').innerHTML = list.map(r => `<option value="${r.id}">${esc(r.name)}</option>`).join('');
  f.elements.namedItem('companyId').innerHTML = companyOptions(companies[0].id);
  renderDrivers();
  $('#driverDlg').showModal();
};
$('#companies').onclick = () => { renderCompanies(); $('#companyDlg').showModal(); };
$('#roles').onclick = () => { renderRoles(); $('#roleDlg').showModal(); };
$('#orderStatus').onclick = () => run(async () => {
  orderStatuses = await api('/order-statuses');
  renderOrderStatuses();
  $('#statusDlg').showModal();
});

$('#statusList').onclick = e => run(async () => {
  const code = e.target.closest('[data-code]')?.dataset.code;
  if (!code || !e.target.matches('[data-rename]')) return;
  const s = orderStatuses.find(x => x.code === code);
  const name = prompt('Tên hiển thị của trạng thái "' + code + '"', s.name);
  if (!name) return;
  const description = prompt('Mô tả (để trống nếu không có)', s.description ?? '');
  await api('/admin/order-statuses/' + encodeURIComponent(code), { method: 'PUT', body: { name, description: description ?? '' } });
  orderStatuses = await api('/order-statuses');
  renderOrderStatuses();
  toast('Đã lưu trạng thái');
});

$('#orderType').onclick = () => run(async () => {
  orderTypes = await api('/order-types');
  renderOrderTypes();
  $('#typeDlg').showModal();
});

$('#typeForm').onsubmit = e => { e.preventDefault(); run(async () => {
  await api('/admin/order-types', { method: 'POST', body: Object.fromEntries(new FormData(e.target)) });
  e.target.reset();
  orderTypes = await api('/order-types');
  renderOrderTypes();
  toast('Đã thêm loại đơn');
}); };

$('#typeList').onclick = e => run(async () => {
  const id = e.target.closest('[data-id]')?.dataset.id;
  const t = orderTypes.find(x => x.id === id);
  if (!t) return;
  if (e.target.matches('[data-rename]')) {
    const name = prompt('Tên loại đơn', t.name);
    if (!name) return;
    const description = prompt('Mô tả (để trống nếu không có)', t.description ?? '');
    await api('/admin/order-types/' + id, { method: 'PUT', body: { name, description: description ?? '' } });
  } else if (e.target.matches('[data-delete]')) {
    if (!confirm('Xóa loại đơn "' + t.name + '"?')) return;
    await api('/admin/order-types/' + id, { method: 'DELETE' });
  } else return;
  orderTypes = await api('/order-types');
  renderOrderTypes();
});
document.querySelectorAll('[data-close]').forEach(b => b.onclick = () => b.closest('dialog').close());
const shift = n => { $('#date').value = new Date(Date.parse($('#date').value) + n * 864e5).toISOString().slice(0, 10); run(load); };
$('#prev').onclick = () => shift(-1);
$('#next').onclick = () => shift(1);
$('#date').onchange = () => run(load);

await requirePermission(PERM.pageAdmin);
// Chỉ hiện nút làm việc được với quyền tương ứng
$('#drivers').style.display = can(PERM.staffManage) ? '' : 'none';
$('#companies').style.display = can(PERM.companyManage) ? '' : 'none';
$('#roles').style.display = can(PERM.roleView) ? '' : 'none';
$('#orderStatus').style.display = can(PERM.orderStatusManage) ? '' : 'none';
$('#orderType').style.display = can(PERM.orderTypeManage) ? '' : 'none';
$('#add').style.display = can(PERM.orderCreate) ? '' : 'none';
$('#date').value = today();
await run(load);
setInterval(() => { if (!document.querySelector('dialog[open]')) run(load); }, 20000);
