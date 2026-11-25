// Поиск по длинным спискам (select.search): поле фильтра перед списком
document.querySelectorAll('select.search').forEach(function (s) {
    var i = document.createElement('input'); i.placeholder = 'Qidirish...'; i.size = 20;
    var all = Array.from(s.options).map(function (o) { return [o.value, o.text]; });
    i.addEventListener('input', function () {
        var q = i.value.toLowerCase(), cur = s.value;
        s.innerHTML = '';
        all.forEach(function (o) {
            if (!q || o[0] === '' || o[1].toLowerCase().indexOf(q) >= 0) {
                var e = new Option(o[1], o[0]); if (o[0] === cur) e.selected = true; s.add(e);
            }
        });
        if (s.options.length === 2) s.selectedIndex = 1;
    });
    s.parentNode.insertBefore(i, s);
});
