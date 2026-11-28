// Gọi thật endpoint cùng origin, hiển thị status + header + JSON.
// Tham số lấy từ data-* của nút bấm; nếu nút không có thì lấy từ thẻ .demo (trang Playground).
// Event delegation để chạy đúng cả khi Blazor enhanced navigation thay DOM.
(() => {
  const pretty = (text) => {
    try { return JSON.stringify(JSON.parse(text), null, 2); } catch { return text; }
  };
  const tone = (s) => (s >= 200 && s < 300 ? 'ok' : s >= 400 && s < 500 ? 'warn' : 'err');
  const tag = (text, cls = '') => `<span class="tag ${cls}">${text}</span>`;
  const SHOWN = ['cache-control', 'age', 'retry-after', 'etag', 'content-encoding', 'content-length'];

  async function readSse(res, out, max = 3) {
    const reader = res.body.getReader();
    const dec = new TextDecoder();
    let buf = '', n = 0;
    while (n < max) {
      const { value, done } = await reader.read();
      if (done) break;
      buf += dec.decode(value, { stream: true });
      const events = buf.split('\n\n'); buf = events.pop();
      for (const e of events) {
        const data = e.split('\n').filter(l => l.startsWith('data:')).map(l => l.slice(5).trim()).join('');
        if (data) { n++; out.textContent += (out.textContent ? '\n\n' : '') + `// event ${n}\n` + pretty(data); }
      }
    }
    reader.cancel();
  }

  document.addEventListener('click', async (ev) => {
    const btn = ev.target.closest('[data-run]');
    if (!btn) return;
    const card = btn.closest('.demo');
    const d = btn.dataset.url ? btn.dataset : card.dataset;
    const { method, url, body, sse, head } = d;
    const repeat = Number(d.repeat || 1);
    const result = card.querySelector('.result');
    const status = result.querySelector('.status');
    const out = result.querySelector('pre');
    const req = result.querySelector('.req');
    if (req) req.textContent = `${method} ${url}` + (body ? `  ${body}` : '');
    btn.disabled = true; out.textContent = ''; status.innerHTML = tag('Đang gọi…');
    result.classList.add('show');

    const init = { method, headers: { 'Accept-Language': 'vi' } };
    if (body) {
      const form = url.startsWith('/forms') || url.startsWith('/webhooks');
      init.headers['Content-Type'] = form ? 'application/x-www-form-urlencoded' : 'application/json';
      init.body = body;
    }
    const t0 = performance.now();
    try {
      if (repeat > 1) {
        const lines = [];
        for (let i = 1; i <= repeat; i++) {
          const res = await fetch(url, init);
          const text = (await res.text()).replace(/\s+/g, ' ').slice(0, 160);
          const extra = ['age', 'retry-after'].map(h => res.headers.get(h) ? `${h}: ${res.headers.get(h)}` : '').filter(Boolean).join(', ');
          lines.push(`Lần ${i}: ${res.status}${extra ? '  [' + extra + ']' : ''}\n  ${text || '(body rỗng)'}`);
          out.textContent = lines.join('\n');
          status.innerHTML = tag(`${i}/${repeat} request`) + tag(`${res.status}`, tone(res.status));
        }
        return;
      }
      const res = await fetch(url, init);
      const ms = Math.round(performance.now() - t0);
      const enc = res.headers.get('content-encoding');
      const ct = (res.headers.get('content-type') || '').split(';')[0];
      status.innerHTML = tag(`${res.status} ${res.statusText || ''}`, tone(res.status)) + tag(`${ms} ms`) +
        (ct ? tag(ct) : '') + (enc ? tag(`nén: ${enc}`, 'ok') : '');
      if (head) out.textContent = SHOWN.map(h => res.headers.get(h) ? `${h}: ${res.headers.get(h)}` : '').filter(Boolean).join('\n');
      else if (sse) await readSse(res, out);
      else {
        const text = await res.text();
        out.textContent = text ? pretty(text).slice(0, 6000) : '(body rỗng)';
      }
    } catch (e) {
      status.innerHTML = tag('Lỗi mạng', 'err'); out.textContent = String(e);
    } finally { btn.disabled = false; }
  });
})();
