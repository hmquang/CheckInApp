export const $ = (s, el = document) => el.querySelector(s);
export const STATUS = { New: 'Chưa giao', Assigned: 'Chờ nhận', Accepted: 'Đã nhận', CheckedIn: 'Đã check in', Completed: 'Hoàn thành', Cancelled: 'Đã hủy' };

// Luôn escape dữ liệu người dùng nhập trước khi đưa vào HTML
export const esc = v => String(v ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const fmt = (d, o) => new Intl.DateTimeFormat('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh', ...o }).format(new Date(d));
export const hhmm = d => fmt(d, { hour: '2-digit', minute: '2-digit', hourCycle: 'h23' });
export const day = d => fmt(d, { weekday: 'short', day: '2-digit', month: '2-digit' });

export function toast(msg) {
  $('#toast')?.remove();
  const t = Object.assign(document.createElement('div'), { id: 'toast', textContent: msg });
  (document.querySelector('dialog[open]') ?? document.body).append(t);
  setTimeout(() => t.remove(), 3500);
}

export async function api(path, { method = 'GET', body } = {}) {
  const form = body instanceof FormData;
  const res = await fetch('/api' + path, {
    method,
    headers: body && !form ? { 'Content-Type': 'application/json' } : {},
    body: body && !form ? JSON.stringify(body) : body
  });
  if (res.status === 401 && path !== '/login' && path !== '/me') { location.href = '/'; throw new Error('Hết phiên đăng nhập'); }
  const text = await res.text();
  const data = text && res.headers.get('content-type')?.includes('json') ? JSON.parse(text) : null;
  if (!res.ok) throw new Error(data?.error ?? (res.status === 429 ? 'Thử lại sau 1 phút.' : 'Có lỗi (' + res.status + ')'));
  return data;
}

export const run = async fn => { try { await fn(); } catch (e) { toast(e.message); } };

export async function requireRole(role) {
  const me = await api('/me').catch(() => ({}));
  if (me.role !== role) location.href = '/';
  $('#who').textContent = me.name;
  $('#logout').onclick = async () => { await api('/logout', { method: 'POST' }); location.href = '/'; };
  return me;
}

export function photos(o) {
  const one = (file, kind, label, at) => file ? `<figure><a href="/api/orders/${o.id}/photos/${kind}" target="_blank">
    <img src="/api/orders/${o.id}/photos/${kind}" alt="${label}"></a>${label} · ${hhmm(at)}</figure>` : '';
  return `<div class="photos">${one(o.checkInPhoto, 'checkin', 'Bảng đón', o.checkedInAt)}${one(o.bookingPhoto, 'booking', 'Booking', o.completedAt)}</div>`;
}
