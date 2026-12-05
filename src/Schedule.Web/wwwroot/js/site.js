// 時間選擇（_QuarterTime）：小時＋15 分鐘下拉，同步到隱藏欄位，並在隱藏欄位上觸發 input 事件。
// 其他程式要設定時間時呼叫 qtimeSet('欄位 id', 'HH:mm')；會自動進位到 15 分鐘。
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
        m = Math.ceil(m / 15) * 15;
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
