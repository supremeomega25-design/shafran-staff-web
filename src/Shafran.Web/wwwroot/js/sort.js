// Сортировка таблиц .sortable по клику на заголовок (числа "1 234,56" понимаются)
(function () {
    function val(td) {
        var t = (td && td.textContent || '').trim();
        var n = t.replace(/\s| /g, '').replace(',', '.');
        return /^-?\d+(\.\d+)?$/.test(n) ? parseFloat(n) : t.toLowerCase();
    }
    document.querySelectorAll('table.sortable').forEach(function (table) {
        var head = table.tHead; if (!head) return;
        var row = head.rows[head.rows.length - 1];
        Array.prototype.forEach.call(row.cells, function (th, i) {
            if (th.querySelector('a')) return;
            th.addEventListener('click', function () {
                var body = table.tBodies[0]; if (!body) return;
                var asc = th.dataset.dir !== 'asc'; th.dataset.dir = asc ? 'asc' : 'desc';
                var idx = i;
                if (head.rows.length > 1) { // учесть rowspan первой строки
                    var shift = 0;
                    Array.prototype.forEach.call(head.rows[0].cells, function (c) { if (c.rowSpan > 1) shift++; });
                    idx = i + shift;
                }
                Array.prototype.slice.call(body.rows).sort(function (a, b) {
                    var x = val(a.cells[idx]), y = val(b.cells[idx]);
                    return (x > y ? 1 : x < y ? -1 : 0) * (asc ? 1 : -1);
                }).forEach(function (r) { body.appendChild(r); });
            });
        });
    });
})();
