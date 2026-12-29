import { $, api, run, esc, hhmm, day, STATUS, TYPES, photos, requirePermission, PERM, toast } from '/common.js';

let items = [], showDone = false, busy = false;

async function load() { items = await api('/driver/orders'); render(); }

function render() {
  const shown = items.filter(x => (x.order.status === 'Completed') === showDone);
  $('#tabTodo').className = showDone ? '' : 'primary';
  $('#tabDone').className = showDone ? 'primary' : '';
  $('#list').innerHTML = shown.map(card).join('') || '<p class="muted">Không có đơn nào.</p>';
}

function card({ order: o, checkInOpensAt }) {
  const d = o.details;
  const camera = (action, label, disabled) => `<label class="btn primary big" ${disabled ? 'style="opacity:.45"' : ''}>📷 ${label}
    <input type="file" accept="image/*" capture="environment" data-photo="${action}" ${disabled ? 'disabled' : ''} hidden></label>`;
  const early = Date.now() < new Date(checkInOpensAt);
  const actions = {
    Assigned: '<button class="primary big" data-accept>Nhận đơn</button><button class="danger big" data-reject>Từ chối</button>',
    Accepted: camera('checkin', 'Check in: chụp bảng đón', early) +
      (early ? `<div class="muted">Mở check in lúc ${hhmm(checkInOpensAt)} ${day(checkInOpensAt)}</div>` : ''),
    CheckedIn: camera('complete', 'Đã đón khách: chụp booking')
  }[o.status] ?? '';
  return `<article class="card" data-id="${o.id}">
    <div class="row between"><span><span class="time">${hhmm(d.pickupAt)}</span> ${day(d.pickupAt)}</span><span class="badge ${o.status}">${STATUS[o.status]}</span></div>
    <b>${esc(d.customerName)}</b> <span class="muted">${esc(o.code)} · ${esc(d.vehicleType)}${d.type ? ' · ' + esc(TYPES[d.type] || d.type) : ''} ${d.flightNo ? '· ✈ ' + esc(d.flightNo) : ''}</span>
    <div class="route"><div>${esc(d.pickupPlace)}</div><div>${esc(d.dropoffPlace)}</div></div>
    ${d.customerPhone ? `<div>Liên hệ: <a href="tel:${esc(d.customerPhone)}">${esc(d.customerPhone)}</a></div>` : ''}
    ${d.note ? `<div class="muted">Ghi chú: ${esc(d.note)}</div>` : ''}
    ${photos(o)}${actions}
  </article>`;
}

// Thu nhỏ ảnh trước khi gửi để đỡ tốn 4G
async function shrink(file) {
  const img = await createImageBitmap(file, { imageOrientation: 'from-image' });
  const scale = Math.min(1, 1600 / Math.max(img.width, img.height));
  const canvas = Object.assign(document.createElement('canvas'), { width: img.width * scale, height: img.height * scale });
  canvas.getContext('2d').drawImage(img, 0, 0, canvas.width, canvas.height);
  return new Promise((ok, fail) => canvas.toBlob(b => b ? ok(b) : fail(new Error('Không đọc được ảnh')), 'image/jpeg', 0.82));
}

// GPS chỉ có khi chạy HTTPS; không lấy được thì vẫn check in bình thường
const locate = () => new Promise(ok => navigator.geolocation
  ? navigator.geolocation.getCurrentPosition(p => ok(p.coords), () => ok(null), { timeout: 5000, maximumAge: 60000 })
  : ok(null));

$('#list').onchange = e => run(async () => {
  const action = e.target.dataset.photo, file = e.target.files?.[0];
  if (!action || !file || busy) return;
  busy = true;
  const id = e.target.closest('[data-id]').dataset.id;
  try {
    toast('Đang gửi ảnh…');
    const [photo, pos] = await Promise.all([shrink(file), locate()]);
    const body = new FormData();
    body.append('photo', photo, 'photo.jpg');
    if (pos) { body.append('lat', pos.latitude); body.append('lng', pos.longitude); }
    await api(`/driver/orders/${id}/${action}`, { method: 'POST', body });
    toast(action === 'checkin' ? 'Đã check in ✔' : 'Đã hoàn thành đơn ✔');
  } finally { busy = false; e.target.value = ''; await load(); }
});

$('#list').onclick = e => run(async () => {
  const id = e.target.closest('[data-id]')?.dataset.id;
  let action, body;
  if (e.target.matches('[data-accept]')) action = 'accept';
  else if (e.target.matches('[data-reject]')) {
    const reason = prompt('Lý do từ chối?');
    if (reason === null) return;
    action = 'reject'; body = { reason };
  } else return;
  e.target.disabled = true;
  try { await api(`/driver/orders/${id}/${action}`, { method: 'POST', body }); }
  finally { await load(); }
});

$('#tabTodo').onclick = () => { showDone = false; render(); };
$('#tabDone').onclick = () => { showDone = true; render(); };

await requirePermission(PERM.pageDriver);
await run(load);
setInterval(() => { if (!busy) run(load); }, 20000);
