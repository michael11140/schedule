// 時間選擇（_QuarterTime）：小時＋分鐘下拉（data-step 分鐘為單位，加班請假 15、工作分配 5），同步到隱藏欄位，並在隱藏欄位上觸發 input 事件。
// 其他程式要設定時間時呼叫 qtimeSet('欄位 id', 'HH:mm')；會自動進位到那個單位。
(() => {
    function sync(box) {
        const hidden = document.getElementById(box.dataset.target);
        const h = box.querySelector('.qtime-h').value;
        const m = box.querySelector('.qtime-m').value;
        hidden.value = h ? `${h}:${m}` : '';
        hidden.dispatchEvent(new Event('input', { bubbles: true }));
    }

    window.qtimeSet = (id, hhmm) => {
        const box = document.querySelector(`.qtime[data-target="${id}"]`);
        if (!box || !hhmm) return;
        let [h, m] = hhmm.split(':').map(Number);
        const step = Number(box.dataset.step) || 15;
        m = Math.ceil(m / step) * step;
        if (m === 60) { m = 0; h = (h + 1) % 24; }
        box.querySelector('.qtime-h').value = String(h).padStart(2, '0');
        box.querySelector('.qtime-m').value = String(m).padStart(2, '0');
        sync(box);
    };

    document.querySelectorAll('.qtime').forEach(box =>
        box.querySelectorAll('select').forEach(s => s.addEventListener('change', () => sync(box))));
})();

// 刪除前確認（<form data-confirm="確定刪除這筆…？">）：按刪除時在頁面上跳出確認視窗（Bootstrap modal），
// 按「確定刪除」才送出。不用瀏覽器的 confirm()，因為有些瀏覽器（例如 Claude 桌面版內建瀏覽器）不顯示它、直接當成取消。
(() => {
    let modal, pending;
    function dialog() {
        if (modal) return modal;
        const el = document.createElement('div');
        el.className = 'modal fade';
        el.tabIndex = -1;
        el.setAttribute('aria-hidden', 'true');
        el.innerHTML = `
            <div class="modal-dialog modal-dialog-centered modal-sm">
                <div class="modal-content">
                    <div class="modal-header py-2">
                        <h5 class="modal-title h6">確認刪除</h5>
                        <button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="關閉"></button>
                    </div>
                    <div class="modal-body" data-msg></div>
                    <div class="modal-footer py-2">
                        <button type="button" class="btn btn-secondary btn-sm" data-bs-dismiss="modal">取消</button>
                        <button type="button" class="btn btn-danger btn-sm" data-ok>確定刪除</button>
                    </div>
                </div>
            </div>`;
        document.body.append(el);
        el.querySelector('[data-ok]').addEventListener('click', () => {
            const form = pending;
            pending = null;
            modal.hide();
            if (form) { form.dataset.confirmed = '1'; form.requestSubmit(); }
        });
        el.addEventListener('shown.bs.modal', () => el.querySelector('[data-ok]').focus());
        modal = new bootstrap.Modal(el);
        modal.el = el;
        return modal;
    }
    document.addEventListener('submit', e => {
        const form = e.target;
        if (!form.dataset || !form.dataset.confirm) return;
        if (form.dataset.confirmed === '1') { form.dataset.confirmed = ''; return; }
        e.preventDefault();
        const m = dialog();
        m.el.querySelector('[data-msg]').textContent = form.dataset.confirm;
        pending = form;
        m.show();
    });
})();

// 工作分配表（_TaskBoard）的拖曳，只在可以編輯時（.tv[data-editable]）啟用；時間都以 5 分鐘為單位。
// 1. 在某個人的直行空白處按住往上下拖一段 → 放開後到新增頁，帶入這個人和拖的時間範圍；只點一下照舊（那一列起一小時）。
// 2. 拖工作色塊右上角（開始）或右下角（結束）→ 放開後直接存檔（POST /Tasks/Resize），再重新載入畫面。
// 3. 按住 Ctrl 拖工作色塊到某個人的直行 → 複製一份給那個人、從放下的時間開始（POST /Tasks/Copy），再重新載入畫面。
(() => {
    const STEP = 5;
    const fmt = m => { m = ((m % 1440) + 1440) % 1440; return `${String(Math.floor(m / 60)).padStart(2, '0')}:${String(m % 60).padStart(2, '0')}`; };
    const token = () => document.querySelector('#tv-token input[name="__RequestVerificationToken"]')?.value || '';

    // 滑鼠在這個直行的高度 → 班別時間軸上的分鐘（從到班時間起，夾在表格範圍內）
    function minutesAt(col, clientY, round) {
        const tv = col.closest('.tv');
        const start = Number(tv.dataset.start), total = Number(tv.dataset.total);
        const r = col.getBoundingClientRect();
        const ratio = Math.min(1, Math.max(0, (clientY - r.top) / r.height));
        return start + round(ratio * total / STEP) * STEP;
    }
    const pct = (tv, m) => (m - Number(tv.dataset.start)) / Number(tv.dataset.total) * 100;

    document.querySelectorAll('.tv[data-editable]').forEach(tv => {
        const start = Number(tv.dataset.start), total = Number(tv.dataset.total);

        // ---------- 拖一段空白 → 新增 ----------
        tv.querySelectorAll('.tv-col').forEach(col => {
            col.addEventListener('pointerdown', e => {
                if (e.button !== 0 || e.pointerType === 'touch' || e.target.closest('.tv-bar')) return;
                e.preventDefault();
                const y0 = e.clientY;
                const a0 = minutesAt(col, y0, Math.floor);
                let a = a0, b = a0 + STEP, moved = false;
                const sel = document.createElement('div');
                sel.className = 'tv-sel';
                col.append(sel);
                const draw = () => {
                    sel.style.top = pct(tv, a) + '%';
                    sel.style.height = (pct(tv, b) - pct(tv, a)) + '%';
                    sel.textContent = `${fmt(a)}–${fmt(b)}`;
                    sel.hidden = !moved;
                };
                draw();
                col.setPointerCapture(e.pointerId);
                const move = ev => {
                    if (Math.abs(ev.clientY - y0) > 4) moved = true;
                    const m = minutesAt(col, ev.clientY, Math.round);
                    a = Math.min(a0, m); b = Math.max(a0 + STEP, m);
                    if (m < a0) { a = m; b = a0 + STEP; }
                    draw();
                };
                const up = ev => {
                    col.removeEventListener('pointermove', move);
                    col.removeEventListener('pointerup', up);
                    sel.remove();
                    if (!moved) {
                        // 只點一下：照原本的格子連結（那一列起一小時）
                        const slot = document.elementsFromPoint(ev.clientX, ev.clientY).find(el => el.classList?.contains('tv-slot'));
                        if (slot?.href) location.href = slot.href;
                        return;
                    }
                    const q = new URLSearchParams({ date: tv.dataset.date, emp: col.dataset.emp, start: fmt(a), end: fmt(b) });
                    location.href = `${tv.dataset.create}?${q}`;
                };
                col.addEventListener('pointermove', move);
                col.addEventListener('pointerup', up);
            });
        });

        // ---------- 拖色塊角落 → 改時間 ----------
        tv.querySelectorAll('.tv-bar[data-id]').forEach(bar => {
            const col = bar.closest('.tv-col');
            let suppressClick = false;
            bar.addEventListener('click', e => { if (suppressClick) { e.preventDefault(); suppressClick = false; } });
            // 按住 Ctrl 拖色塊 → 複製一份給放下去那一直行的人，從放下的時間開始（長度不變；整個班的照樣整個班）
            bar.addEventListener('pointerdown', e => {
                if (e.button !== 0 || !(e.ctrlKey || e.metaKey) || e.target.closest('.tv-grip')) return;
                e.preventDefault();
                const whole = bar.dataset.whole === '1';
                const top = parseFloat(bar.style.top), height = parseFloat(bar.style.height);
                const a0 = Math.round((start + top / 100 * total) / STEP) * STEP;
                const len = Math.round(height / 100 * total / STEP) * STEP;
                const grab = minutesAt(col, e.clientY, Math.round) - a0;   // 抓在色塊的哪裡
                const ghost = bar.cloneNode(true);
                ghost.classList.add('tv-ghost');
                ghost.removeAttribute('href');
                ghost.querySelectorAll('.tv-grip').forEach(g => g.remove());
                ghost.style.left = '2px';
                ghost.style.width = 'calc(100% - 4px)';
                let target = null, at = a0, moved = false;
                const y0 = e.clientY, x0 = e.clientX;
                bar.setPointerCapture(e.pointerId);
                const move = ev => {
                    if (Math.abs(ev.clientY - y0) + Math.abs(ev.clientX - x0) > 4) moved = true;
                    if (!moved) return;
                    const c = document.elementsFromPoint(ev.clientX, ev.clientY)
                        .map(el => el.closest?.('.tv[data-editable] .tv-col')).find(Boolean);
                    if (!c) { ghost.remove(); target = null; return; }
                    const t = c.closest('.tv');
                    const s = Number(t.dataset.start), n = Number(t.dataset.total);
                    if (whole) { at = null; ghost.style.top = '0%'; ghost.style.height = '100%'; }
                    else {
                        at = Math.min(s + n - len, Math.max(s, minutesAt(c, ev.clientY, Math.round) - grab));
                        ghost.style.top = pct(t, at) + '%';
                        ghost.style.height = (len / n * 100) + '%';
                        const r = ghost.querySelector('.tv-range');
                        if (r) r.textContent = `${fmt(at)}–${fmt(at + len)}`;
                    }
                    if (ghost.parentElement !== c) c.append(ghost);
                    target = c;
                };
                const up = async () => {
                    bar.removeEventListener('pointermove', move);
                    bar.removeEventListener('pointerup', up);
                    ghost.remove();
                    if (!moved) return;
                    suppressClick = true;
                    setTimeout(() => { suppressClick = false; }, 300);
                    if (!target) return;
                    const t = target.closest('.tv');
                    const body = new URLSearchParams({ __RequestVerificationToken: token(), id: bar.dataset.id, emp: target.dataset.emp });
                    if (!whole) body.set('start', fmt(at));
                    const res = await fetch(t.dataset.copy, { method: 'POST', body });
                    if (!res.ok) alert(await res.text() || '複製失敗');
                    location.reload();
                };
                bar.addEventListener('pointermove', move);
                bar.addEventListener('pointerup', up);
            });

            bar.querySelectorAll('.tv-grip').forEach(grip => {
                grip.addEventListener('pointerdown', e => {
                    if (e.button !== 0) return;
                    e.preventDefault();
                    e.stopPropagation();
                    const top = parseFloat(bar.style.top), height = parseFloat(bar.style.height);
                    let a = Math.round((start + top / 100 * total) / STEP) * STEP;
                    let b = Math.round((start + (top + height) / 100 * total) / STEP) * STEP;
                    const orig = [a, b];
                    const range = bar.querySelector('.tv-range');
                    const isTop = grip.classList.contains('top');
                    bar.classList.add('resizing');
                    grip.setPointerCapture(e.pointerId);
                    const move = ev => {
                        const m = minutesAt(col, ev.clientY, Math.round);
                        if (isTop) a = Math.min(m, b - STEP); else b = Math.max(m, a + STEP);
                        bar.style.top = pct(tv, a) + '%';
                        bar.style.height = (pct(tv, b) - pct(tv, a)) + '%';
                        range.textContent = `${fmt(a)}–${fmt(b)}`;
                    };
                    const up = async () => {
                        grip.removeEventListener('pointermove', move);
                        grip.removeEventListener('pointerup', up);
                        suppressClick = true;
                        setTimeout(() => { suppressClick = false; }, 300);
                        bar.classList.remove('resizing');
                        if (a === orig[0] && b === orig[1]) return;
                        const body = new URLSearchParams({ __RequestVerificationToken: token(), id: bar.dataset.id, start: fmt(a), end: fmt(b) });
                        const res = await fetch(tv.dataset.resize, { method: 'POST', body });
                        if (!res.ok) alert(await res.text() || '儲存失敗');
                        location.reload();
                    };
                    grip.addEventListener('pointermove', move);
                    grip.addEventListener('pointerup', up);
                });
            });
        });
    });
})();
