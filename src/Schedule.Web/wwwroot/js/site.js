// 多語言：t('中文原文', 參數…) 回傳目前語言的字串（{0}、{1} 代入參數），找不到就回傳原文。
// 對照表由 _Layout 輸出到 window.i18n；要用的 key 先登記在 _Layout 的 jsKeys。
window.t = (key, ...args) => {
    const s = (window.i18n && window.i18n[key]) || key;
    return args.length ? s.replace(/\{(\d+)\}/g, (m, i) => args[i] ?? m) : s;
};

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

// 開始、結束的「日期＋時間」欄位（新增加班、修改加班、新增修改工作共用，和請假表單一樣的操作）：
// opts = { day: () => 'yyyy-MM-dd'（所屬日）, startDate, endDate（日期欄位）, start, end（_QuarterTime 的隱藏欄位）,
//          shift: () => ({ start: 'HH:mm', end: 'HH:mm' }) 或 null（目前選的人的班別）, onStart, onChange }
// 1. 改開始日期 → 結束日期跟著移動同樣天數（結束不早於開始）。
// 2. 班別跨午夜（離班不晚於到班）的人，選的開始時間早於到班時間就自動把開始日期設成隔天，否則是所屬日。
// 3. 改結束時間 → 結束日期設成「不早於開始日期、且結束晚於開始」的最早一天（例如 22:00 開始、02:00 結束就是隔天）；
//    開始時間改了讓結束不晚於開始時，結束日期也照這個規則調整。
// 4. 所屬日（opts.day()）改了，呼叫回傳物件的 dayChanged()，開始、結束日期跟著移動同樣天數。
// 回傳 { at(日期, 時間) → 毫秒（UTC 算，只用來比大小）, addDays, dayChanged }。
window.datedRange = opts => {
    const { startDate, endDate, start, end } = opts;
    const minutes = v => { const [h, m] = v.split(':').map(Number); return h * 60 + m; };
    const dayMs = d => Date.parse(d + 'T00:00:00Z');
    const at = (d, t) => dayMs(d) + minutes(t) * 60000;
    const addDays = (d, n) => new Date(dayMs(d) + n * 86400000).toISOString().slice(0, 10);
    const diffDays = (a, b) => Math.round((dayMs(a) - dayMs(b)) / 86400000);
    const changed = () => opts.onChange?.();
    let lastStartDate = startDate.value, lastDay = opts.day();
    const crossing = sh => sh && sh.end <= sh.start;
    // 不早於開始日期、且結束晚於開始的最早一天
    const minEndDate = () => at(startDate.value, end.value) <= at(startDate.value, start.value) ? addDays(startDate.value, 1) : startDate.value;
    const endInvalid = () => start.value && end.value && startDate.value && endDate.value && at(endDate.value, end.value) <= at(startDate.value, start.value);

    startDate.addEventListener('change', () => {
        if (lastStartDate && endDate.value && startDate.value) endDate.value = addDays(endDate.value, diffDays(startDate.value, lastStartDate));
        if (!endDate.value || endDate.value < startDate.value) endDate.value = startDate.value;
        lastStartDate = startDate.value;
        changed();
    });
    endDate.addEventListener('change', changed);

    start.addEventListener('input', () => {
        const sh = opts.shift?.(), day = opts.day();
        if (start.value && day && crossing(sh)) {
            startDate.value = start.value < sh.start ? addDays(day, 1) : day;
            lastStartDate = startDate.value;
        }
        if (endInvalid()) endDate.value = minEndDate();
        opts.onStart?.();
        changed();
    });
    end.addEventListener('input', () => {
        const sh = opts.shift?.(), day = opts.day();
        if (end.value && startDate.value) {
            if (start.value) endDate.value = minEndDate();
            else if (day && crossing(sh)) endDate.value = end.value < sh.start ? addDays(day, 1) : day;
        }
        changed();
    });

    return {
        at, addDays,
        dayChanged() {
            const d = opts.day();
            if (lastDay && d && lastDay !== d) {
                const n = diffDays(d, lastDay);
                if (startDate.value) startDate.value = addDays(startDate.value, n);
                if (endDate.value) endDate.value = addDays(endDate.value, n);
                lastStartDate = startDate.value;
            }
            lastDay = d;
            changed();
        },
    };
};

// 刪除前確認（<form data-confirm="確定刪除這筆…？">）：按刪除時在頁面上跳出確認視窗（Bootstrap modal），
// 按「確定刪除」才送出。不是刪除的（修改、重設密碼）加 data-confirm-ok="確定修改"，按鈕和標題改成那個字、按鈕變藍色。
// 不用瀏覽器的 confirm()，因為有些瀏覽器（例如 Claude 桌面版內建瀏覽器）不顯示它、直接當成取消。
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
                        <h5 class="modal-title h6" data-title>${t('確認刪除')}</h5>
                        <button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="${t('關閉')}"></button>
                    </div>
                    <div class="modal-body" data-msg></div>
                    <div class="modal-footer py-2">
                        <button type="button" class="btn btn-secondary btn-sm" data-bs-dismiss="modal">${t('取消')}</button>
                        <button type="button" class="btn btn-danger btn-sm" data-ok>${t('確定刪除')}</button>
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
        const ok = form.dataset.confirmOk;
        const btn = m.el.querySelector('[data-ok]');
        btn.textContent = ok || t('確定刪除');
        btn.className = 'btn btn-sm ' + (ok ? 'btn-primary' : 'btn-danger');
        m.el.querySelector('[data-title]').textContent = ok ? t('確認') : t('確認刪除');
        pending = form;
        m.show();
    });
})();

// 工作分配表（_TaskBoard）的滑鼠操作，只在可以編輯時（.tv[data-editable="1"]）啟用；時間都以 5 分鐘為單位。
// 1. 在某個人的直行空白處按住往上下拖一段 → 放開後到新增頁，帶入這個人和拖過的格子（以一格＝一小時為單位）；只點一下不動作，點兩下才到新增頁（那一列起一小時）。
// 2. 拖工作色塊上緣、下緣（右上角、右下角有小把手）→ 改開始、結束時間，放開後直接存檔（POST /Tasks/Resize）。
// 3. 按住工作色塊中間拖到任意一格 → 移動：換時間（長度不變）、拖到別人的直行就轉給他（POST /Tasks/Move）。
// 4. 點兩下色塊 → 修改頁（點一下不動作）。
// 5. 色塊右上角「⋯」→ 選單：修改、複製（之後點任意一格放下，POST /Tasks/Copy；Esc 取消）、刪除。
// 存檔後都重新載入畫面，重疊、超出班的提醒照樣顯示。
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
    // 滑鼠底下是哪一個人的直行（可以是別的班別的表）
    const colAt = (x, y) => document.elementsFromPoint(x, y).map(el => el.closest?.('.tv[data-editable="1"] .tv-col')).find(Boolean) || null;

    // 色塊的開始（分鐘）、長度、是不是整個班
    function barInfo(bar) {
        const tv = bar.closest('.tv');
        const start = Number(tv.dataset.start), total = Number(tv.dataset.total);
        const top = parseFloat(bar.style.top), height = parseFloat(bar.style.height);
        return {
            a: Math.round((start + top / 100 * total) / STEP) * STEP,
            len: Math.round(height / 100 * total / STEP) * STEP,
            whole: bar.dataset.whole === '1'
        };
    }

    // 移動、複製時跟著滑鼠的半透明色塊；放在 c 這一直行，開始時間 = 滑鼠位置 - grab。回傳開始時間（整個班回傳 null）
    function makeGhost(bar) {
        const g = bar.cloneNode(true);
        g.classList.add('tv-ghost');
        g.removeAttribute('href');
        g.querySelectorAll('.tv-grip, .tv-menu').forEach(x => x.remove());
        g.style.left = '2px';
        g.style.width = 'calc(100% - 4px)';
        return g;
    }
    function placeGhost(g, c, clientY, info, grab) {
        const t = c.closest('.tv');
        const s = Number(t.dataset.start), n = Number(t.dataset.total);
        let at = null;
        if (info.whole) { g.style.top = '0%'; g.style.height = '100%'; }
        else {
            at = Math.min(s + n - info.len, Math.max(s, minutesAt(c, clientY, Math.round) - grab));
            g.style.top = pct(t, at) + '%';
            g.style.height = (info.len / n * 100) + '%';
            const r = g.querySelector('.tv-range');
            if (r) r.textContent = `${fmt(at)}–${fmt(at + info.len)}`;
        }
        if (g.parentElement !== c) c.append(g);
        return at;
    }

    // ---------- 拖到班外：問要不要報加班 ----------
    // 直行的 data-allowed 是這個人能上班的時段（班＋已登記的加班），相連的合成一段
    function allowedOf(col) {
        const list = (col.dataset.allowed || '').split(',').filter(Boolean).map(s => s.split('-').map(Number)).sort((x, y) => x[0] - y[0]);
        const out = [];
        for (const [s, e] of list) {
            if (out.length && s <= out[out.length - 1][1]) out[out.length - 1][1] = Math.max(out[out.length - 1][1], e);
            else out.push([s, e]);
        }
        return out;
    }
    // a～b 沒被蓋到的部分，往外取整到 15 分鐘（加班的單位）；和後端 TaskTimeline.Uncovered 一樣
    function uncovered(segs, a, b) {
        const gaps = [];
        let at = a;
        for (const [s, e] of segs) {
            if (e <= at) continue;
            if (s >= b) break;
            if (s > at) gaps.push([at, s]);
            at = Math.max(at, e);
        }
        if (at < b) gaps.push([at, b]);
        return gaps.map(([x, y]) => [Math.floor(x / 15) * 15, Math.ceil(y / 15) * 15]);
    }
    let otModal = null;
    function otDialog() {
        if (otModal) return otModal;
        const el = document.createElement('div');
        el.className = 'modal fade';
        el.tabIndex = -1;
        el.innerHTML = `
            <div class="modal-dialog modal-dialog-centered">
                <div class="modal-content">
                    <div class="modal-header py-2">
                        <h5 class="modal-title fs-6">${t('超出上班時間')}</h5>
                        <button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="${t('取消')}"></button>
                    </div>
                    <div class="modal-body" data-msg></div>
                    <div class="modal-footer py-2">
                        <button type="button" class="btn btn-secondary" data-bs-dismiss="modal">${t('取消')}</button>
                        <button type="button" class="btn btn-secondary" data-pick="no"></button>
                        <button type="button" class="btn btn-secondary" data-pick="cap"></button>
                        <button type="button" class="btn btn-primary" data-pick="yes"></button>
                    </div>
                </div>
            </div>`;
        document.body.append(el);
        otModal = new bootstrap.Modal(el);
        otModal.el = el;
        return otModal;
    }
    // 按鈕文字給 null 就不顯示那個按鈕
    function ask(msg, buttons) {
        const m = otDialog();
        m.el.querySelector('[data-msg]').textContent = msg;
        for (const key of ['yes', 'cap', 'no']) {
            const b = m.el.querySelector(`[data-pick="${key}"]`);
            b.textContent = buttons[key] ?? '';
            b.hidden = !buttons[key];
        }
        return new Promise(resolve => {
            let answer = null;
            const pick = e => { answer = e.target.dataset.pick; m.hide(); };
            m.el.querySelectorAll('[data-pick]').forEach(b => b.onclick = pick);
            m.el.addEventListener('hidden.bs.modal', () => resolve(answer), { once: true });
            m.show();
        });
    }
    // 工作要放在 col 這個人的 a～b：都在班內（含已登記的加班）就照放；超出時問
    // 「報加班」→ 照放並把超出的部分登記成加班；
    // 超過每日、每月上限時只提醒，另外多一個「加到上限」→ 只報到上限，工作夾進「能上班的時段＋上限」；
    // 「不用」→ 夾回能上班的時段（move 長度不變、resize 只切掉超出的）；取消 → null
    async function decide(col, a, b, mode) {
        const segs = allowedOf(col);
        const gaps = uncovered(segs, a, b);
        if (!segs.length || !gaps.length) return { a, b, overtime: false };
        // 夾回去的目標：和這段重疊最多的時段，都沒重疊就選最近的
        const score = ([s, e]) => Math.min(b, e) - Math.max(a, s);
        const [s, e] = segs.reduce((x, y) => score(y) > score(x) ? y : x);
        // 把 a～b 夾進 lo～hi（move 長度不變往內挪，resize 切掉超出的部分）
        const clamp = (lo, hi) => {
            if (mode === 'move') {
                const len = b - a;
                const x = Math.max(lo, Math.min(a, hi - len));
                return [x, x + len];
            }
            let x = Math.max(a, lo), y = Math.min(b, hi);
            if (y - x < STEP) { x = Math.max(lo, Math.min(x, hi - STEP)); y = x + STEP; }
            return [x, y];
        };
        const [na, nb] = clamp(s, e);
        // 每日工時上限、每月加班上限：還能加多少分鐘（超過只提醒，後端存檔後也會再提醒一次）
        const need = gaps.reduce((t, [x, y]) => t + y - x, 0);
        const day = Number(col.dataset.roomDay ?? Infinity), month = Number(col.dataset.roomMonth ?? Infinity);
        const room = Math.floor(Math.max(0, Math.min(day, month)) / 15) * 15;
        // 超出的是下班後（往後加）還是到班前（往前加）；上限＝能上班時段的邊界再加上剩下的額度
        const after = b > e;
        const limit = after ? e + room : s - room;
        // 按鈕只寫加班到幾點（到班前的寫幾點開始）
        const otLabel = (x, y) => {
            const g = uncovered(segs, x, y);
            return after ? t('加班到 {0}', fmt(g[g.length - 1][1])) : t('{0} 開始加班', fmt(g[0][0]));
        };
        let cap = null;
        if (need > room && room >= 15) {
            const [ca, cb] = clamp(after ? s : limit, after ? limit : e);
            if (uncovered(segs, ca, cb).length) cap = { a: ca, b: cb, label: otLabel(ca, cb) };
        }
        const which = day <= month ? t('每日工時上限') : t('每月加班上限');
        // 上限只提醒：超過時照樣可以「加班到」，另外給「加到上限」的選擇
        const pick = await ask(
            (after ? t('{0} 加班上限到 {1}（{2}）。', col.dataset.name || '', fmt(limit), which) : t('{0} 加班上限從 {1}（{2}）。', col.dataset.name || '', fmt(limit), which))
                + (need > room ? t('這次會超過上限，仍可以登記。') : ''),
            { yes: otLabel(a, b), cap: cap?.label, no: t('不加班') });
        if (pick === 'yes') return { a, b, overtime: true };
        if (pick === 'cap' && cap) return { a: cap.a, b: cap.b, overtime: true };
        if (pick === 'no') return { a: na, b: nb, overtime: false };
        return null;
    }

    // ---------- 拖過表的上下緣：表慢慢長出一列一列（最多到 data-grow-min／data-grow-max，也就是某人的每日工時上限） ----------
    // 色塊、底色區塊的位置是「佔整條時間軸的 %」，長出一列後總長變了，全部重新換算；新的那列整列灰底（不在班內）
    function grow(tv, before) {
        const s = Number(tv.dataset.start), n = Number(tv.dataset.total);
        if (before ? s <= Number(tv.dataset.growMin) : s + n >= Number(tv.dataset.growMax)) return false;
        const n2 = n + 60, s2 = before ? s - 60 : s;
        tv.querySelectorAll('.tv-col > :not(.tv-slot)').forEach(el => {
            if (!el.style.top) return;
            const m0 = s + parseFloat(el.style.top) / 100 * n, len = parseFloat(el.style.height) / 100 * n;
            el.style.top = `${(m0 - s2) / n2 * 100}%`;
            el.style.height = `${len / n2 * 100}%`;
        });
        tv.dataset.start = s2;
        tv.dataset.total = n2;
        tv.style.setProperty('--hours', n2 / 60);
        const row = before ? s2 : s + n;
        const label = Object.assign(document.createElement('div'), { className: 'tv-hour', textContent: fmt(row) });
        const hours = tv.querySelector('.tv-hours');
        if (before) hours.prepend(label); else hours.append(label);
        tv.querySelectorAll('.tv-col').forEach(col => {
            const slot = Object.assign(document.createElement('div'), { className: 'tv-slot' });
            const slots = col.querySelectorAll('.tv-slot');
            if (before) slots[0].before(slot); else slots[slots.length - 1].after(slot);
            const off = Object.assign(document.createElement('div'), { className: 'tv-off', title: t('不在班內') });
            off.style.top = `${(row - s2) / n2 * 100}%`;
            off.style.height = `${60 / n2 * 100}%`;
            col.append(off);
        });
        return true;
    }
    // 拖曳時每 0.4 秒看一次：滑鼠停在（或超過）直行的上下緣就長一列，長完呼叫 onGrow 重畫；回傳停止的函式
    function autoGrow(getCol, getY, onGrow) {
        const id = setInterval(() => {
            const c = getCol(), y = getY();
            if (!c || y == null) return;
            const r = c.getBoundingClientRect(), tv = c.closest('.tv');
            if (y >= r.bottom - 4 && grow(tv, false)) {
                if (r.bottom > innerHeight - 60) scrollBy(0, 40);
                onGrow();
            } else if (y <= r.top + 4 && grow(tv, true)) onGrow();
        }, 400);
        return () => clearInterval(id);
    }
    // 滑鼠在直行上下方（超出表格）時，水平位置還在原本那一直行就當成那一直行（才能拖到邊緣讓表長出來）
    const colNear = (x, y, last) => colAt(x, y) || (last && (r => x >= r.left && x <= r.right)(last.getBoundingClientRect()) ? last : null);

    async function post(url, data) {
        const res = await fetch(url, { method: 'POST', body: new URLSearchParams({ __RequestVerificationToken: token(), ...data }) });
        // 失敗時把訊息記下來，重新載入後顯示在頁面上方（不用 alert()，有些瀏覽器不顯示它）
        if (!res.ok) sessionStorage.setItem('flashError', (await res.text()) || t('儲存失敗'));
        location.reload();
    }

    // ---------- 複製模式：選單按「複製」後，點任意一格放下 ----------
    let copying = null;
    function startCopy(bar) {
        const info = barInfo(bar);
        const ghost = makeGhost(bar);
        const tip = document.createElement('div');
        tip.className = 'tv-tip alert alert-primary py-2 px-3 shadow';
        tip.textContent = t('複製「{0}」：點任意一個人的任意一格放下（Esc 或點表格外面取消）', bar.querySelector('.tv-label')?.textContent || t('工作'));
        document.body.append(tip);
        document.body.classList.add('tv-copying');
        copying = { bar, info, ghost, tip, at: null, col: null };
    }
    function stopCopy() {
        if (!copying) return;
        copying.ghost.remove();
        copying.tip.remove();
        document.body.classList.remove('tv-copying');
        copying = null;
    }
    document.addEventListener('pointermove', e => {
        if (!copying) return;
        const c = colAt(e.clientX, e.clientY);
        copying.col = c;
        if (!c) { copying.ghost.remove(); return; }
        copying.at = placeGhost(copying.ghost, c, e.clientY, copying.info, 0);
    });
    document.addEventListener('click', e => {
        if (!copying) return;
        e.preventDefault();
        e.stopPropagation();
        const c = colAt(e.clientX, e.clientY);
        const { bar, info } = copying;
        const at = c ? placeGhost(copying.ghost, c, e.clientY, info, 0) : null;
        stopCopy();
        if (!c) return;
        const data = { id: bar.dataset.id, emp: c.dataset.emp };
        (async () => {
            if (!info.whole) {
                const r = await decide(c, at, at + info.len, 'move');
                if (!r) return;
                data.startMin = r.a;
                if (r.overtime) data.overtime = 'true';
            }
            post(c.closest('.tv').dataset.copy, data);
        })();
    }, true);
    document.addEventListener('keydown', e => { if (e.key === 'Escape') { stopCopy(); closeMenu(); } });

    // ---------- 「⋯」選單 ----------
    let menu = null;
    function closeMenu() { menu?.remove(); menu = null; }
    function openMenu(btn, bar) {
        closeMenu();
        const tv = bar.closest('.tv');
        menu = document.createElement('div');
        menu.className = 'dropdown-menu show tv-menu-list shadow';
        const item = (text, fn, cls = '') => {
            const b = document.createElement('button');
            b.type = 'button';
            b.className = `dropdown-item ${cls}`;
            b.textContent = text;
            b.addEventListener('click', ev => { ev.preventDefault(); ev.stopPropagation(); closeMenu(); fn(); });
            menu.append(b);
        };
        item(t('修改'), () => { location.href = bar.href; });
        item(t('複製'), () => startCopy(bar));
        menu.append(Object.assign(document.createElement('div'), { className: 'dropdown-divider' }));
        item(t('刪除'), () => {
            const f = document.createElement('form');
            f.method = 'post';
            f.action = `${tv.dataset.delete}/${bar.dataset.id}`;
            f.dataset.confirm = t('確定刪除這筆工作？派給的人都會一起取消。');
            f.hidden = true;
            f.append(Object.assign(document.createElement('input'), { type: 'hidden', name: '__RequestVerificationToken', value: token() }));
            document.body.append(f);
            f.requestSubmit();
        }, 'text-danger');
        document.body.append(menu);
        const r = btn.getBoundingClientRect();
        menu.style.position = 'fixed';
        menu.style.top = `${r.bottom + 2}px`;
        menu.style.left = `${Math.max(4, r.right - menu.offsetWidth)}px`;
    }
    document.addEventListener('pointerdown', e => { if (menu && !menu.contains(e.target)) closeMenu(); });

    document.querySelectorAll('.tv[data-editable="1"]').forEach(tv => {
        // 表的開始、總長會在拖曳時長出來（grow），所以每次都重新讀
        const tvStart = () => Number(tv.dataset.start), tvTotal = () => Number(tv.dataset.total);

        // ---------- 拖一段空白 → 新增 ----------
        tv.querySelectorAll('.tv-col').forEach(col => {
            col.addEventListener('pointerdown', e => {
                if (copying || e.button !== 0 || e.pointerType === 'touch' || e.target.closest('.tv-bar')) return;
                e.preventDefault();
                // 拖一段新增以「一格」（一小時的列）為單位，不用拖到分鐘；精確時間等色塊出來再拖上下緣調整
                const y0 = e.clientY;
                // 滑鼠所在那一列的開始時間（分鐘）
                const rowAt = y => {
                    const r = col.getBoundingClientRect(), rows = tvTotal() / 60;
                    return tvStart() + Math.min(rows - 1, Math.max(0, Math.floor((y - r.top) / r.height * rows))) * 60;
                };
                const m0 = rowAt(y0);
                let a = m0, b = a + 60, moved = false, lastY = null;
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
                const follow = () => {
                    const m1 = rowAt(lastY);
                    a = Math.min(m0, m1);
                    b = Math.max(m0, m1) + 60;
                    draw();
                };
                const move = ev => {
                    if (Math.abs(ev.clientY - y0) > 4) moved = true;
                    lastY = ev.clientY;
                    follow();
                };
                const stopGrow = autoGrow(() => col, () => moved ? lastY : null, follow);
                const up = async () => {
                    stopGrow();
                    col.removeEventListener('pointermove', move);
                    col.removeEventListener('pointerup', up);
                    sel.remove();
                    if (!moved) return;   // 只點一下：不動作（點兩下才新增）
                    // 拖到班外：問要不要報加班（是 → 新增頁「幫他報加班」先勾好；不用 → 時間切回班內）
                    const r = await decide(col, a, b, 'resize');
                    if (!r) { location.reload(); return; }
                    const q = new URLSearchParams({ date: tv.dataset.date, emp: col.dataset.emp, startMin: r.a, endMin: r.b });
                    if (r.overtime) q.set('overtime', 'true');
                    location.href = `${tv.dataset.create}?${q}`;
                };
                col.addEventListener('pointermove', move);
                col.addEventListener('pointerup', up);
            });

            // 空白格子：點一下不動作，點兩下才到新增頁（那一列起一小時）；鍵盤按 Enter（detail = 0）照常進去
            col.addEventListener('click', e => {
                if (e.target.closest('.tv-slot') && e.detail !== 0) e.preventDefault();
            });
            col.addEventListener('dblclick', e => {
                if (copying || e.target.closest('.tv-bar')) return;
                const slot = document.elementsFromPoint(e.clientX, e.clientY).find(el => el.classList?.contains('tv-slot'));
                if (slot?.href) location.href = slot.href;
            });
        });

        tv.querySelectorAll('.tv-bar[data-id]').forEach(bar => {
            const col = bar.closest('.tv-col');
            let suppressClick = false;
            // 點一下不動作（避免拖曳、點選時誤進修改頁），點兩下才到修改頁；鍵盤按 Enter（detail = 0）照常進去
            bar.addEventListener('click', e => {
                if (suppressClick) { e.preventDefault(); suppressClick = false; return; }
                if (e.detail !== 0) e.preventDefault();
            });
            bar.addEventListener('dblclick', e => {
                if (copying || e.target.closest('.tv-grip, .tv-menu')) return;
                e.preventDefault();
                location.href = bar.href;
            });
            const suppress = () => { suppressClick = true; setTimeout(() => { suppressClick = false; }, 300); };

            // ---------- 「⋯」 ----------
            const dots = bar.querySelector('.tv-menu');
            dots?.addEventListener('pointerdown', e => e.stopPropagation());
            dots?.addEventListener('click', e => { e.preventDefault(); e.stopPropagation(); if (!copying) openMenu(dots, bar); });
            dots?.addEventListener('keydown', e => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); openMenu(dots, bar); } });

            // ---------- 拖整塊 → 移動時間、轉給別人 ----------
            bar.addEventListener('pointerdown', e => {
                if (copying || e.button !== 0 || e.pointerType === 'touch' || e.target.closest('.tv-grip, .tv-menu')) return;
                e.preventDefault();
                const info = barInfo(bar);
                const grab = info.whole ? 0 : minutesAt(col, e.clientY, Math.round) - info.a;   // 抓在色塊的哪裡
                const ghost = makeGhost(bar);
                const x0 = e.clientX, y0 = e.clientY;
                let target = null, at = info.a, moved = false, last = null;
                bar.setPointerCapture(e.pointerId);
                const move = ev => {
                    if (!moved && Math.abs(ev.clientY - y0) + Math.abs(ev.clientX - x0) <= 4) return;
                    moved = true;
                    last = ev;
                    bar.classList.add('moving');
                    target = colNear(ev.clientX, ev.clientY, target);
                    if (!target) { ghost.remove(); return; }
                    at = placeGhost(ghost, target, ev.clientY, info, grab);
                };
                const stopGrow = autoGrow(() => target, () => last?.clientY, () => last && move(last));
                const up = async () => {
                    stopGrow();
                    bar.removeEventListener('pointermove', move);
                    bar.removeEventListener('pointerup', up);
                    ghost.remove();
                    bar.classList.remove('moving');
                    if (!moved) return;            // 只點一下：不動作（點兩下才到修改頁）
                    suppress();
                    if (!target) return;           // 放在表格外面：取消
                    if (target === col && (info.whole || at === info.a)) return;
                    const data = { id: bar.dataset.id, from: col.dataset.emp, to: target.dataset.emp };
                    if (!info.whole) {
                        // 放到班外（含換給沒加班的人）：問要不要報加班；選「不用」就夾回班內
                        const r = await decide(target, at, at + info.len, 'move');
                        if (!r) return;
                        if (target === col && r.a === info.a && !r.overtime) return;
                        if (r.a !== info.a) data.startMin = r.a;
                        if (r.overtime) data.overtime = 'true';
                    }
                    post(target.closest('.tv').dataset.move, data);
                };
                bar.addEventListener('pointermove', move);
                bar.addEventListener('pointerup', up);
            });

            // ---------- 拖上緣、下緣 → 改開始、結束時間 ----------
            bar.querySelectorAll('.tv-grip').forEach(grip => {
                grip.addEventListener('pointerdown', e => {
                    if (copying || e.button !== 0) return;
                    e.preventDefault();
                    e.stopPropagation();
                    const top = parseFloat(bar.style.top), height = parseFloat(bar.style.height);
                    let a = Math.round((tvStart() + top / 100 * tvTotal()) / STEP) * STEP;
                    let b = Math.round((tvStart() + (top + height) / 100 * tvTotal()) / STEP) * STEP;
                    const orig = [a, b];
                    const range = bar.querySelector('.tv-range');
                    const isTop = grip.classList.contains('top');
                    bar.classList.add('resizing');
                    grip.setPointerCapture(e.pointerId);
                    const draw = () => {
                        bar.style.top = pct(tv, a) + '%';
                        bar.style.height = (pct(tv, b) - pct(tv, a)) + '%';
                        range.textContent = `${fmt(a)}–${fmt(b)}`;
                    };
                    let lastY = null;
                    const move = ev => {
                        lastY = ev.clientY;
                        const m = minutesAt(col, ev.clientY, Math.round);
                        if (isTop) a = Math.min(m, b - STEP); else b = Math.max(m, a + STEP);
                        draw();
                    };
                    // 拉到上下緣停住：表長出一列，色塊跟著拉長
                    const stopGrow = autoGrow(() => col, () => lastY, () => move({ clientY: lastY }));
                    const up = async () => {
                        stopGrow();
                        grip.removeEventListener('pointermove', move);
                        grip.removeEventListener('pointerup', up);
                        suppress();
                        bar.classList.remove('resizing');
                        if (a === orig[0] && b === orig[1]) return;
                        // 拉到班外：問要不要報加班；「不用」就切回班內，取消就還原
                        const r = await decide(col, a, b, 'resize');
                        if (!r) { [a, b] = orig; draw(); return; }
                        [a, b] = [r.a, r.b];
                        draw();
                        if (a === orig[0] && b === orig[1]) return;
                        const data = { id: bar.dataset.id, startMin: a, endMin: b, emp: col.dataset.emp };
                        if (r.overtime) data.overtime = 'true';
                        post(tv.dataset.resize, data);
                    };
                    grip.addEventListener('pointermove', move);
                    grip.addEventListener('pointerup', up);
                });
            });
        });
    });
})();

// 月班表（.sched）的格子：滑鼠移過去馬上顯示說明框（班別、請假、加班、當天的工作分配各時段），
// 取代瀏覽器內建的 title 提示（要等一秒、不能換行排版）。title 的內容搬到 data-tip，並留在 aria-label 給螢幕閱讀器。
// 點兩下格子跳到 data-href 的網址（每日安排，或登入後休假格的新增加班頁；由後端依 CellTarget 算好，這裡不判斷規則）。
(() => {
    const cells = document.querySelectorAll('.sched td.cell[title]');
    if (!cells.length) return;
    const tip = Object.assign(document.createElement('div'), { className: 'sched-tip' });
    tip.hidden = true;
    document.body.append(tip);
    cells.forEach(td => {
        td.dataset.tip = td.title;
        td.setAttribute('aria-label', td.title);
        td.removeAttribute('title');
        td.addEventListener('mouseenter', () => {
            const [head, ...rest] = td.dataset.tip.split('\n');
            tip.replaceChildren(Object.assign(document.createElement('div'), { className: 'fw-semibold', textContent: head }));
            for (const line of rest)
                tip.append(Object.assign(document.createElement('div'), { textContent: line, className: line.endsWith('：') ? 'mt-1 text-muted' : '' }));
            tip.hidden = false;
            const r = td.getBoundingClientRect();
            const w = tip.offsetWidth, h = tip.offsetHeight;
            let x = r.left + r.width / 2 - w / 2, y = r.bottom + 6;
            if (y + h > innerHeight - 4) y = r.top - h - 6;
            x = Math.max(4, Math.min(innerWidth - w - 4, x));
            tip.style.left = `${x}px`;
            tip.style.top = `${y}px`;
        });
        td.addEventListener('mouseleave', () => { tip.hidden = true; });
        if (td.dataset.href) {
            td.classList.add('to-tasks');
            td.addEventListener('dblclick', () => { location.href = td.dataset.href; });
        }
    });
    addEventListener('scroll', () => { tip.hidden = true; }, true);
})();

// 日期欄位一律顯示「年/月/日」（2026/12/07）：瀏覽器內建的日期欄位會依電腦語系顯示成 12/07/2026 或 07/12/2026，
// 所以把每個 <input type="date">（和 type="month"，顯示 2026/12）換成一個文字框＋📅 按鈕：
// - 文字框可以直接打 2026/12/7、2026-12-07 或 20261207，離開或按 Enter 就換成 2026/12/07；
// - 📅 打開瀏覽器的月曆挑日期；
// - 原本的日期欄位保留（隱藏，name、id、驗證都在它上面），實際送出的仍是 2026-12-07，
//   頁面上原本的程式照樣讀寫它的 value、聽它的 change 事件（程式改 value 時文字框也會跟著變）。
(() => {
    const desc = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value');
    const pad = n => String(n).padStart(2, '0');

    function setup(input) {
        const month = input.type === 'month';
        const show = v => v ? v.replaceAll('-', '/') : '';
        function parse(text) {
            const t = text.trim();
            if (!t) return '';
            const m = month
                ? t.match(/^(\d{4})[\/\-.]?(\d{1,2})$/)
                : t.match(/^(\d{4})(\d{2})(\d{2})$/) || t.match(/^(\d{4})[\/\-.](\d{1,2})[\/\-.](\d{1,2})$/);
            if (!m) return null;
            const y = +m[1], mo = +m[2], d = month ? 1 : +m[3];
            const dt = new Date(y, mo - 1, d);
            if (dt.getFullYear() !== y || dt.getMonth() !== mo - 1 || dt.getDate() !== d) return null;
            return month ? `${y}-${pad(mo)}` : `${y}-${pad(mo)}-${pad(d)}`;
        }

        const small = input.classList.contains('form-control-sm');
        const group = document.createElement('div');
        group.className = `input-group flex-nowrap date-box${small ? ' input-group-sm' : ''}`;
        const text = document.createElement('input');
        text.type = 'text';
        text.className = `form-control${small ? ' form-control-sm' : ''} date-text`;
        text.placeholder = month ? 'YYYY/MM' : 'YYYY/MM/DD';
        text.inputMode = 'numeric';
        text.autocomplete = 'off';
        text.maxLength = month ? 7 : 10;
        text.disabled = input.disabled;
        if (input.id) {
            text.id = `${input.id}_text`;
            document.querySelectorAll(`label[for="${input.id}"]`).forEach(l => l.htmlFor = text.id);
        }
        // 有 <label> 就沿用 label 的文字當名稱；格式放在 title 當補充說明
        if (input.getAttribute('aria-label')) text.setAttribute('aria-label', input.getAttribute('aria-label'));
        else if (!text.id || !document.querySelector(`label[for="${text.id}"]`)) text.setAttribute('aria-label', month ? t('年/月') : t('年/月/日'));
        text.title = month ? t('格式：年/月，例如 2026/12') : t('格式：年/月/日，例如 2026/12/07（也可以打 20261207）');
        const btn = document.createElement('button');
        btn.type = 'button';
        btn.className = 'btn btn-secondary date-pick';
        btn.textContent = '📅';
        btn.title = month ? t('選月份') : t('從月曆選日期');
        btn.setAttribute('aria-label', btn.title);
        btn.disabled = input.disabled;

        input.parentNode.insertBefore(group, input);
        group.append(text, btn, input);
        input.classList.add('date-native');
        input.tabIndex = -1;
        input.setAttribute('aria-hidden', 'true');
        text.value = show(desc.get.call(input));

        // 程式直接設定 input.value 時，文字框跟著更新
        Object.defineProperty(input, 'value', {
            get() { return desc.get.call(this); },
            set(v) { desc.set.call(this, v); text.value = show(desc.get.call(this)); text.classList.remove('is-invalid'); },
            configurable: true
        });

        function commit() {
            const v = parse(text.value);
            if (v === null) { text.classList.add('is-invalid'); return false; }
            text.classList.remove('is-invalid');
            text.value = show(v);
            if (v !== desc.get.call(input)) {
                desc.set.call(input, v);
                input.dispatchEvent(new Event('input', { bubbles: true }));
                input.dispatchEvent(new Event('change', { bubbles: true }));
            }
            return true;
        }
        text.addEventListener('change', commit);
        text.addEventListener('keydown', e => { if (e.key === 'Enter' && !commit()) e.preventDefault(); });
        // 月曆選好 → 文字框更新
        input.addEventListener('change', () => { text.value = show(desc.get.call(input)); text.classList.remove('is-invalid'); });
        btn.addEventListener('click', () => {
            try { input.showPicker(); } catch { input.focus(); input.click(); }
        });
    }

    document.querySelectorAll('input[type="date"], input[type="month"]').forEach(setup);
})();

// 拖曳存檔失敗時（post() 記在 sessionStorage）：重新載入後在頁面上方顯示紅色訊息，和伺服器的 TempData["Error"] 一樣的樣子
(() => {
    const msg = sessionStorage.getItem('flashError');
    if (!msg) return;
    sessionStorage.removeItem('flashError');
    const main = document.querySelector('main');
    if (!main) return;
    const box = document.createElement('div');
    box.className = 'alert alert-danger alert-dismissible fade show';
    box.setAttribute('role', 'alert');
    box.textContent = msg;
    const close = document.createElement('button');
    close.type = 'button';
    close.className = 'btn-close';
    close.dataset.bsDismiss = 'alert';
    close.setAttribute('aria-label', t('關閉'));
    box.append(close);
    main.prepend(box);
})();

// 月加班等級（和 OvertimeCalculator.Level 同一套）：0 上限內、1 超過上限、2 超過異常、3 超過最終；等於上限不算超過。
window.otLevel = (total, cap, abnormal, final) => total > final ? 3 : total > abnormal ? 2 : total > cap ? 1 : 0;
window.otLimit = (level, p) => level === 3 ? p.finalCap : level === 2 ? p.abnormalCap : p.cap;
