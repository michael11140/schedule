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

    async function post(url, data) {
        const res = await fetch(url, { method: 'POST', body: new URLSearchParams({ __RequestVerificationToken: token(), ...data }) });
        if (!res.ok) alert(await res.text() || '儲存失敗');
        location.reload();
    }

    // ---------- 複製模式：選單按「複製」後，點任意一格放下 ----------
    let copying = null;
    function startCopy(bar) {
        const info = barInfo(bar);
        const ghost = makeGhost(bar);
        const tip = document.createElement('div');
        tip.className = 'tv-tip alert alert-primary py-2 px-3 shadow';
        tip.textContent = `複製「${bar.querySelector('.tv-label')?.textContent || '工作'}」：點任意一個人的任意一格放下（Esc 或點表格外面取消）`;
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
        if (!info.whole) data.start = fmt(at);
        post(c.closest('.tv').dataset.copy, data);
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
        item('修改', () => { location.href = bar.href; });
        item('複製', () => startCopy(bar));
        menu.append(Object.assign(document.createElement('div'), { className: 'dropdown-divider' }));
        item('刪除', () => {
            const f = document.createElement('form');
            f.method = 'post';
            f.action = `${tv.dataset.delete}/${bar.dataset.id}`;
            f.dataset.confirm = '確定刪除這筆工作？派給的人都會一起取消。';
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
        const start = Number(tv.dataset.start), total = Number(tv.dataset.total);

        // ---------- 拖一段空白 → 新增 ----------
        tv.querySelectorAll('.tv-col').forEach(col => {
            col.addEventListener('pointerdown', e => {
                if (copying || e.button !== 0 || e.pointerType === 'touch' || e.target.closest('.tv-bar')) return;
                e.preventDefault();
                // 拖一段新增以「一格」（一小時的列）為單位，不用拖到分鐘；精確時間等色塊出來再拖上下緣調整
                const y0 = e.clientY;
                const r = col.getBoundingClientRect();
                const rows = total / 60;
                const rowAt = y => Math.min(rows - 1, Math.max(0, Math.floor((y - r.top) / r.height * rows)));
                const r0 = rowAt(y0);
                let a = start + r0 * 60, b = a + 60, moved = false;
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
                    const r1 = rowAt(ev.clientY);
                    a = start + Math.min(r0, r1) * 60;
                    b = start + (Math.max(r0, r1) + 1) * 60;
                    draw();
                };
                const up = ev => {
                    col.removeEventListener('pointermove', move);
                    col.removeEventListener('pointerup', up);
                    sel.remove();
                    if (!moved) return;   // 只點一下：不動作（點兩下才新增）
                    const q = new URLSearchParams({ date: tv.dataset.date, emp: col.dataset.emp, start: fmt(a), end: fmt(b) });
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
                let target = null, at = info.a, moved = false;
                bar.setPointerCapture(e.pointerId);
                const move = ev => {
                    if (!moved && Math.abs(ev.clientY - y0) + Math.abs(ev.clientX - x0) <= 4) return;
                    moved = true;
                    bar.classList.add('moving');
                    target = colAt(ev.clientX, ev.clientY);
                    if (!target) { ghost.remove(); return; }
                    at = placeGhost(ghost, target, ev.clientY, info, grab);
                };
                const up = () => {
                    bar.removeEventListener('pointermove', move);
                    bar.removeEventListener('pointerup', up);
                    ghost.remove();
                    bar.classList.remove('moving');
                    if (!moved) return;            // 只點一下：不動作（點兩下才到修改頁）
                    suppress();
                    if (!target) return;           // 放在表格外面：取消
                    const sameTime = info.whole || at === info.a;
                    if (target === col && sameTime) return;
                    const data = { id: bar.dataset.id, from: col.dataset.emp, to: target.dataset.emp };
                    if (!sameTime) data.start = fmt(at);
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
                    const up = () => {
                        grip.removeEventListener('pointermove', move);
                        grip.removeEventListener('pointerup', up);
                        suppress();
                        bar.classList.remove('resizing');
                        if (a === orig[0] && b === orig[1]) return;
                        post(tv.dataset.resize, { id: bar.dataset.id, start: fmt(a), end: fmt(b) });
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
// 登入時（表格有 data-tasks）點兩下有班的格子，跳到那天的工作分配頁。
(() => {
    const cells = document.querySelectorAll('.sched td.cell[title]');
    if (!cells.length) return;
    const tasksUrl = document.querySelector('.sched')?.dataset.tasks || '';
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
            if (tasksUrl && td.dataset.date)
                tip.append(Object.assign(document.createElement('div'), { className: 'mt-1 text-primary small', textContent: '點兩下看這天的工作分配' }));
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
        if (tasksUrl && td.dataset.date) {
            td.classList.add('to-tasks');
            td.addEventListener('dblclick', () => { location.href = `${tasksUrl}?date=${td.dataset.date}`; });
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
        else if (!text.id || !document.querySelector(`label[for="${text.id}"]`)) text.setAttribute('aria-label', month ? '年/月' : '年/月/日');
        text.title = month ? '格式：年/月，例如 2026/12' : '格式：年/月/日，例如 2026/12/07（也可以打 20261207）';
        const btn = document.createElement('button');
        btn.type = 'button';
        btn.className = 'btn btn-outline-secondary date-pick';
        btn.textContent = '📅';
        btn.title = month ? '選月份' : '從月曆選日期';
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
