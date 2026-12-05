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

// 刪除前確認（<form data-confirm="確定刪除…？">）：不用 confirm() 跳視窗（有些瀏覽器會擋），
// 改成第一次按下時按鈕變成「再按一次確定刪除」，3 秒內再按一次才送出。
document.addEventListener('submit', e => {
    const form = e.target;
    if (!form.dataset || !form.dataset.confirm || form.dataset.armed === '1') return;
    e.preventDefault();
    const btn = form.querySelector('button[type=submit], button:not([type])');
    if (!btn) return;
    const old = btn.textContent;
    form.dataset.armed = '1';
    btn.textContent = '再按一次確定刪除';
    btn.title = form.dataset.confirm;
    btn.classList.replace('btn-outline-danger', 'btn-danger');
    setTimeout(() => {
        form.dataset.armed = '';
        btn.textContent = old;
        btn.classList.replace('btn-danger', 'btn-outline-danger');
    }, 3000);
});
