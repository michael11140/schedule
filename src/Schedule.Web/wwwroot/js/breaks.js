// 每日休息（工作分配頁 .tv 表上每個人自己的休息塊 .tv-break）的手勢，只在可以編輯時（.tv[data-editable="1"]）啟用；時間以 15 分鐘為單位。
// 獨立於 site.js（site.js 的分配表程式只管工作色塊 .tv-bar[data-id]；休息塊用 data-break-id），由工作分配頁（Today/Index）載入。
// 1. 按住休息塊拖曳 → 在同一個人的直行內上下移動（不換人、不問加班）；點一下不動作。
// 2. 拖休息塊上緣、下緣 → 改開始、結束時間（最長 4 小時）。
// 3. 點兩下 → 頁內小視窗改開始、結束。
// 4. 「⋯」選單 → 修改、刪除、恢復預排。
// 5. 「＋ 新增休息」按鈕（#break-add）→ 小視窗選人、開始、結束。
// 存檔都是 POST（/Breaks/…）後重新載入；失敗時訊息記在 sessionStorage.flashError（site.js 載入時會顯示成紅色訊息）。
// 休息塊的位置是「佔整條時間軸的 %」，site.js 的 grow() 把表長出一列時會一起換算，所以這裡每次都重新讀 tv.dataset.start／total。

// ---------- 純函式：拖曳換算（像素 → 分鐘、貼齊 15 分、邊界、跨夜） ----------
// 時間都是「表的時間軸上的分鐘」（和 data-start 同一條軸，跨夜的班會超過 1440）；start、total 是表目前的起點和總長（分鐘）。
// 不碰 DOM，可以直接在瀏覽器 console 呼叫 breakMath.xxx() 驗證。
window.breakMath = (() => {
    const STEP = 15, MAX = 240;
    const clamp = (v, lo, hi) => Math.max(lo, Math.min(hi, v));
    // 貼齊到最近的 step 分鐘（剛好一半時往後進位）
    const snap = (m, step = STEP) => Math.round(m / step) * step + 0;
    const pad = n => String(n).padStart(2, '0');
    // 時間軸分鐘 → 'HH:mm'（超過 24 小時、負的都繞回來：1500 → '01:00'）
    const clock = m => { m = ((Math.round(m) % 1440) + 1440) % 1440; return `${pad(Math.floor(m / 60))}:${pad(m % 60)}`; };
    // 'HH:mm' → 當天 0 點起算的分鐘
    const parseClock = s => { const [h, m] = s.split(':').map(Number); return h * 60 + m; };
    // 時間軸分鐘 → 佔整條時間軸的百分比
    const pct = (start, total, m) => (m - start) / total * 100;
    // 滑鼠的垂直位置 → 時間軸分鐘（貼齊、夾在表格範圍內）。top、height 是直行在畫面上的位置和高度（像素）
    const minuteAt = (y, top, height, start, total, step = STEP) =>
        clamp(snap(start + clamp((y - top) / height, 0, 1) * total, step), start, start + total);
    // 整塊移動：原本 a～a+len，滑鼠往下移 dy 像素 → 新的 {a, b}；長度不變，夾在表格範圍內
    const move = (a, len, dy, height, start, total, step = STEP) => {
        const na = Math.max(start, Math.min(snap(a + dy / height * total, step), start + total - len));
        return { a: na, b: na + len };
    };
    // 拉上緣到 m：開始最晚到 b - step（至少留一格）、最早不超過表的起點、長度不超過 max
    const resizeTop = (a, b, m, start, total, step = STEP, max = MAX) =>
        ({ a: Math.max(start, b - max, Math.min(m, b - step)), b });
    // 拉下緣到 m：結束最早到 a + step、最晚不超過表的終點、長度不超過 max
    const resizeBottom = (a, b, m, start, total, step = STEP, max = MAX) =>
        ({ a, b: Math.min(start + total, a + max, Math.max(m, a + step)) });
    // 新增休息時預設的時間：從能上班的那一段（segStart～segEnd）開始 4 小時後休 len 分鐘；放不下就放在這一段中間
    // taken：這個人當天已有的休息 [[a, b], ...]（同一條時間軸的分鐘）。預設那段若撞到，就從預設位置往後一格一格（step 分鐘）找第一個不撞、
    // 又放得進這一段的位置；往後都放不下就維持原本的預設（不另外往前找）。
    const suggest = (segStart, segEnd, len = 30, step = STEP, taken = []) => {
        let a = snap(segStart + MAX, step);
        if (a + len > segEnd) a = snap(segStart + (segEnd - segStart - len) / 2, step);
        a = Math.max(segStart, Math.min(a, segEnd - len));
        const hit = c => taken.some(([ta, tb]) => c < tb && c + len > ta);
        if (hit(a)) {
            for (let c = a + step; c + len <= segEnd; c += step)
                if (!hit(c)) return { a: c, b: c + len };
        }
        return { a, b: a + len };
    };
    return { STEP, MAX, snap, clock, parseClock, pct, minuteAt, move, resizeTop, resizeBottom, suggest };
})();

// ---------- 手勢 ----------
(() => {
    const bm = window.breakMath;
    const tr = (key, ...args) => (window.t ? window.t(key, ...args) : key);
    const token = () => document.querySelector('#tv-token input[name="__RequestVerificationToken"]')?.value || '';
    const tvs = [...document.querySelectorAll('.tv[data-editable="1"]')];
    if (tvs.length === 0) return;

    async function send(url, data) {
        return fetch(url, {
            method: 'POST',
            headers: { 'X-Requested-With': 'fetch' },
            body: new URLSearchParams({ __RequestVerificationToken: token(), ...data })
        });
    }
    // 拖曳存檔：成功重新載入；失敗記下訊息再重新載入（紅色訊息顯示在頁面上方）
    async function save(url, data) {
        const res = await send(url, data);
        if (!res.ok) sessionStorage.setItem('flashError', (await res.text()) || tr('儲存失敗'));
        location.reload();
    }
    const view = (brk, tv, r) => {
        const s = Number(tv.dataset.start), n = Number(tv.dataset.total);
        brk.style.top = `${bm.pct(s, n, r.a)}%`;
        brk.style.height = `${bm.pct(s, n, r.b) - bm.pct(s, n, r.a)}%`;
        const label = brk.querySelector('.tv-btime');
        if (label) label.textContent = `${bm.clock(r.a)}–${bm.clock(r.b)}`;
    };

    // ---------- 小視窗：新增、修改 ----------
    let modal = null;
    function dialog() {
        if (modal) return modal;
        const root = document.createElement('div');
        root.className = 'modal fade';
        root.tabIndex = -1;
        const opts = (list) => list.map(v => `<option value="${v}">${v}</option>`).join('');
        const hours = opts(Array.from({ length: 24 }, (_, i) => String(i).padStart(2, '0')));
        const mins = opts(['00', '15', '30', '45']);
        root.innerHTML = `
            <div class="modal-dialog modal-dialog-centered modal-sm">
                <form class="modal-content">
                    <div class="modal-header py-2">
                        <h5 class="modal-title h6" data-title></h5>
                        <button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="${tr('取消')}"></button>
                    </div>
                    <div class="modal-body">
                        <div class="mb-2" data-emp-row>
                            <label class="form-label small mb-1">${tr('人員')}</label>
                            <select class="form-select form-select-sm" data-emp></select>
                        </div>
                        <div class="d-flex align-items-center gap-1 mb-2">
                            <label class="form-label small mb-0 me-1" style="width:2.5rem">${tr('開始')}</label>
                            <select class="form-select form-select-sm w-auto" data-sh>${hours}</select>:<select class="form-select form-select-sm w-auto" data-sm>${mins}</select>
                        </div>
                        <div class="d-flex align-items-center gap-1 mb-2">
                            <label class="form-label small mb-0 me-1" style="width:2.5rem">${tr('結束')}</label>
                            <select class="form-select form-select-sm w-auto" data-eh>${hours}</select>:<select class="form-select form-select-sm w-auto" data-em>${mins}</select>
                        </div>
                        <div class="text-danger small" data-err hidden></div>
                    </div>
                    <div class="modal-footer py-2">
                        <button type="button" class="btn btn-secondary btn-sm" data-bs-dismiss="modal">${tr('取消')}</button>
                        <button type="submit" class="btn btn-primary btn-sm" data-save>${tr('儲存')}</button>
                    </div>
                </form>
            </div>`;
        document.body.append(root);
        modal = new bootstrap.Modal(root);
        modal.root = root;
        return modal;
    }
    const q = (m, sel) => m.root.querySelector(sel);
    const setTime = (m, which, mm) => {
        const [h, mi] = bm.clock(mm).split(':');
        q(m, `[data-${which}h]`).value = h;
        q(m, `[data-${which}m]`).value = mi;
    };
    const getTime = (m, which) => `${q(m, `[data-${which}h]`).value}:${q(m, `[data-${which}m]`).value}`;

    // 開小視窗；onSubmit(start, end, emp) 回傳 fetch 的結果，失敗時把訊息顯示在視窗裡
    function open({ title, emp, a, b, pick, onSubmit, onEmp }) {
        const m = dialog();
        q(m, '[data-title]').textContent = title;
        const sel = q(m, '[data-emp]');
        q(m, '[data-emp-row]').hidden = !pick;
        if (pick) {
            sel.innerHTML = '';
            for (const p of pick) sel.append(Object.assign(document.createElement('option'), { value: p.emp, textContent: `${p.name}（${p.emp}）` }));
            sel.value = emp ?? pick[0].emp;
            sel.onchange = () => { const r = onEmp?.(sel.value); if (r) { setTime(m, 's', r.a); setTime(m, 'e', r.b); } };
        }
        setTime(m, 's', a);
        setTime(m, 'e', b);
        const err = q(m, '[data-err]');
        err.hidden = true;
        const form = q(m, 'form');
        form.onsubmit = async e => {
            e.preventDefault();
            const start = getTime(m, 's'), end = getTime(m, 'e');
            if (start === end) { err.textContent = tr('開始和結束不能相同'); err.hidden = false; return; }
            const btn = q(m, '[data-save]');
            btn.disabled = true;
            try {
                const res = await onSubmit(start, end, sel.value);
                if (res.ok) { location.reload(); return; }
                err.textContent = (await res.text()) || tr('儲存失敗');
                err.hidden = false;
            } finally { btn.disabled = false; }
        };
        m.show();
    }

    // ---------- 「⋯」選單 ----------
    let menu = null;
    const closeMenu = () => { menu?.remove(); menu = null; };
    function submitForm(action, fields, confirm, ok) {
        const f = document.createElement('form');
        f.method = 'post';
        f.action = action;
        f.dataset.confirm = confirm;
        if (ok) f.dataset.confirmOk = ok;
        f.hidden = true;
        for (const [name, value] of Object.entries({ __RequestVerificationToken: token(), ...fields }))
            f.append(Object.assign(document.createElement('input'), { type: 'hidden', name, value }));
        document.body.append(f);
        f.requestSubmit();   // site.js 的確認視窗會接手（data-confirm），按確定才真的送出
    }
    function openMenu(btn, brk, tv) {
        closeMenu();
        menu = document.createElement('div');
        menu.className = 'dropdown-menu show tv-menu-list shadow';
        const item = (text, fn, cls = '') => {
            const b = Object.assign(document.createElement('button'), { type: 'button', className: `dropdown-item ${cls}`, textContent: text });
            b.addEventListener('click', ev => { ev.preventDefault(); ev.stopPropagation(); closeMenu(); fn(); });
            menu.append(b);
        };
        item(tr('修改'), () => edit(brk, tv));
        item(tr('恢復預排'), () => submitForm(tv.dataset.breakRestore,
            { emp: brk.closest('.tv-col').dataset.emp, date: tv.dataset.date },
            tr('把這個人這天的休息恢復成班別預排的時間？調整過的休息會被取代。'), tr('恢復預排')));
        menu.append(Object.assign(document.createElement('div'), { className: 'dropdown-divider' }));
        item(tr('刪除'), () => submitForm(tv.dataset.breakDelete, { id: brk.dataset.breakId }, tr('確定刪除這段休息？')), 'text-danger');
        document.body.append(menu);
        const r = btn.getBoundingClientRect();
        menu.style.position = 'fixed';
        menu.style.top = `${r.bottom + 2}px`;
        menu.style.left = `${Math.max(4, r.right - menu.offsetWidth)}px`;
    }
    document.addEventListener('pointerdown', e => { if (menu && !menu.contains(e.target)) closeMenu(); });
    document.addEventListener('keydown', e => { if (e.key === 'Escape') closeMenu(); });

    function edit(brk, tv) {
        open({
            title: tr('修改休息'),
            a: Number(brk.dataset.a), b: Number(brk.dataset.b),
            onSubmit: (start, end) => send(tv.dataset.breakUpdate, { id: brk.dataset.breakId, start, end })
        });
    }

    // ---------- 休息塊上的手勢 ----------
    tvs.forEach(tv => {
        const start = () => Number(tv.dataset.start), total = () => Number(tv.dataset.total);
        tv.querySelectorAll('.tv-break[data-break-id]').forEach(brk => {
            const col = brk.closest('.tv-col');
            const a0 = Number(brk.dataset.a), b0 = Number(brk.dataset.b);

            // 通用：按住拖曳。onMove(ev) 回傳新的 {a, b}（畫在畫面上）；放開時有改變就存檔
            function drag(e, cls, onMove) {
                e.preventDefault();
                e.stopPropagation();   // 不讓分配表的「拖一段空白新增工作」接手
                let cur = { a: a0, b: b0 }, moved = false;
                const y0 = e.clientY;
                const target = e.currentTarget;
                target.setPointerCapture(e.pointerId);
                const mv = ev => {
                    if (!moved && Math.abs(ev.clientY - y0) <= 4) return;
                    moved = true;
                    brk.classList.add(cls);
                    cur = onMove(ev, y0);
                    view(brk, tv, cur);
                };
                const up = () => {
                    target.removeEventListener('pointermove', mv);
                    target.removeEventListener('pointerup', up);
                    brk.classList.remove(cls);
                    if (!moved) return;   // 只點一下：不動作
                    if (cur.a === a0 && cur.b === b0) { view(brk, tv, { a: a0, b: b0 }); return; }
                    save(tv.dataset.breakUpdate, { id: brk.dataset.breakId, start: bm.clock(cur.a), end: bm.clock(cur.b) });
                };
                target.addEventListener('pointermove', mv);
                target.addEventListener('pointerup', up);
            }

            // 拖整塊 → 同一個人的直行內上下移動
            brk.addEventListener('pointerdown', e => {
                if (e.button !== 0 || e.pointerType === 'touch' || e.target.closest('.tv-bgrip, .tv-bmenu')) return;
                drag(e, 'moving', (ev, y0) => bm.move(a0, b0 - a0, ev.clientY - y0, col.getBoundingClientRect().height, start(), total()));
            });
            // 拖上緣、下緣 → 改開始、結束
            brk.querySelectorAll('.tv-bgrip').forEach(grip => grip.addEventListener('pointerdown', e => {
                if (e.button !== 0) return;
                const isTop = grip.classList.contains('top');
                drag(e, 'resizing', ev => {
                    const r = col.getBoundingClientRect();
                    const m = bm.minuteAt(ev.clientY, r.top, r.height, start(), total());
                    return isTop ? bm.resizeTop(a0, b0, m, start(), total()) : bm.resizeBottom(a0, b0, m, start(), total());
                });
            }));
            brk.addEventListener('dblclick', e => {
                e.preventDefault();
                e.stopPropagation();   // 不讓分配表的「點兩下空白格子新增工作」接手
                if (!e.target.closest('.tv-bgrip, .tv-bmenu')) edit(brk, tv);
            });
            const dots = brk.querySelector('.tv-bmenu');
            dots?.addEventListener('pointerdown', e => e.stopPropagation());
            dots?.addEventListener('click', e => { e.preventDefault(); e.stopPropagation(); openMenu(dots, brk, tv); });
            dots?.addEventListener('keydown', e => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); openMenu(dots, brk, tv); } });
        });
    });

    // ---------- 「＋ 新增休息」 ----------
    document.getElementById('break-add')?.addEventListener('click', () => {
        const cols = tvs.flatMap(tv => [...tv.querySelectorAll('.tv-col[data-emp]')].map(col => ({ tv, col })));
        if (cols.length === 0) return;
        const seen = new Set();
        const pick = cols.filter(({ col }) => !seen.has(col.dataset.emp) && seen.add(col.dataset.emp))
            .map(({ col }) => ({ emp: col.dataset.emp, name: col.dataset.name || col.dataset.emp }));
        // 預設時間：這個人能上班的第一段，從開始 4 小時後休 30 分鐘
        const guess = emp => {
            const col = cols.find(c => c.col.dataset.emp === emp)?.col;
            const seg = (col?.dataset.allowed || '').split(',').filter(Boolean).map(s => s.split('-').map(Number)).sort((x, y) => x[0] - y[0])[0];
            // 這個人當天已有的休息要避開
            const taken = cols.filter(c => c.col.dataset.emp === emp)
                .flatMap(c => [...c.col.querySelectorAll('.tv-break[data-break-id]')].map(b => [Number(b.dataset.a), Number(b.dataset.b)]));
            return seg ? bm.suggest(seg[0], seg[1], 30, bm.STEP, taken) : { a: 720, b: 750 };
        };
        const first = guess(pick[0].emp);
        const tv = cols[0].tv;
        open({
            title: tr('新增休息'), pick, emp: pick[0].emp, a: first.a, b: first.b, onEmp: guess,
            onSubmit: (start, end, emp) => send(tv.dataset.breakCreate, { emp, date: tv.dataset.date, start, end })
        });
    });
})();
