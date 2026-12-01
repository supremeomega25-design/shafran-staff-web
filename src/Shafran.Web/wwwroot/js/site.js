// Поведение шапки и меню + адаптация таблиц. Логику страниц не меняет.
(function () {
    var body = document.body;
    var nav = document.getElementById('main-nav');
    var toggle = document.querySelector('.nav-toggle');
    var backdrop = document.querySelector('.nav-backdrop');
    var mobile = window.matchMedia('(max-width: 1180px)');
    var canHover = window.matchMedia('(hover: hover)');

    function items() { return nav ? nav.querySelectorAll('.nav-item.has-sub') : []; }

    function closeAll(except) {
        items().forEach(function (li) {
            if (li === except) return;
            li.classList.remove('open');
            var b = li.querySelector(':scope > .nav-link');
            if (b) b.setAttribute('aria-expanded', 'false');
        });
    }

    // выпадающее меню не уходит за правый край экрана
    function fitSub(li) {
        var sub = li.querySelector(':scope > .sub');
        if (!sub || mobile.matches) return;
        sub.classList.remove('align-right');
        var r = sub.getBoundingClientRect();
        if (r.right > window.innerWidth - 8) sub.classList.add('align-right');
    }

    function setOpen(li, open) {
        if (open) { closeAll(mobile.matches ? null : li); fitSub(li); }
        li.classList.toggle('open', open);
        var b = li.querySelector(':scope > .nav-link');
        if (b) b.setAttribute('aria-expanded', open ? 'true' : 'false');
    }

    function setDrawer(open) {
        body.classList.toggle('nav-open', open);
        if (toggle) toggle.setAttribute('aria-expanded', open ? 'true' : 'false');
        if (backdrop) backdrop.hidden = !open;
        if (open) {
            // в панели сразу раскрыт раздел текущей страницы
            var act = nav && nav.querySelector('.nav-item.has-sub.active');
            if (act) setOpen(act, true);
        }
    }

    if (nav) {
        items().forEach(function (li) {
            var btn = li.querySelector(':scope > .nav-link');
            // клик/тап: открыть-закрыть (на телефоне — аккордеон, на десктопе — для тачскрина и клавиатуры)
            btn.addEventListener('click', function (e) {
                e.preventDefault();
                setOpen(li, !li.classList.contains('open'));
            });
            // наведение: на десктопе подстраиваем позицию и закрываем соседние, открытые кликом
            li.addEventListener('mouseenter', function () {
                if (mobile.matches || !canHover.matches) return;
                fitSub(li);
                closeAll(li);
            });
            li.addEventListener('mouseleave', function () {
                if (mobile.matches || !canHover.matches) return;
                li.classList.remove('open');
                btn.setAttribute('aria-expanded', 'false');
            });
            // стрелки вниз/вверх по пунктам
            li.addEventListener('keydown', function (e) {
                var links = Array.prototype.slice.call(li.querySelectorAll('.sub a'));
                var i = links.indexOf(document.activeElement);
                if (e.key === 'ArrowDown') { e.preventDefault(); setOpen(li, true); (links[i + 1] || links[0]).focus(); }
                else if (e.key === 'ArrowUp') { e.preventDefault(); (links[i - 1] || links[links.length - 1]).focus(); }
            });
        });

        // клик вне меню закрывает его
        document.addEventListener('click', function (e) {
            if (!e.target.closest('.nav-item.has-sub') && !mobile.matches) closeAll();
        });
        document.addEventListener('keydown', function (e) {
            if (e.key !== 'Escape') return;
            var open = nav.querySelector('.nav-item.open > .nav-link');
            closeAll();
            if (body.classList.contains('nav-open')) setDrawer(false);
            if (open && !mobile.matches) open.focus();
        });
    }

    if (toggle) toggle.addEventListener('click', function () { setDrawer(!body.classList.contains('nav-open')); });
    if (backdrop) backdrop.addEventListener('click', function () { setDrawer(false); });
    // при переходе с телефона на широкий экран — сбрасываем состояние
    mobile.addEventListener && mobile.addEventListener('change', function () { setDrawer(false); closeAll(); });

    // ---------- Классическое оформление (меню .main-menu) ----------
    var cmenu = document.querySelector('ul.main-menu');
    if (cmenu) {
        var subs = cmenu.querySelectorAll(':scope > li.menu-children');
        var closeC = function (except) { subs.forEach(function (li) { if (li !== except) li.classList.remove('open'); }); };
        subs.forEach(function (li) {
            var a = li.querySelector(':scope > a');
            // «#url» не прыгает наверх страницы; нажатие открывает/закрывает список (телефон, планшет, тачскрин)
            a.addEventListener('click', function (e) {
                e.preventDefault();
                var open = !li.classList.contains('open');
                closeC(li);
                li.classList.toggle('open', open);
                if (open) fitC(li);
            });
            li.addEventListener('mouseenter', function () { if (canHover.matches) { closeC(li); fitC(li); } });
            li.addEventListener('mouseleave', function () { if (canHover.matches) li.classList.remove('open'); });
        });
        function fitC(li) {
            var ul = li.querySelector(':scope > ul'); if (!ul) return;
            ul.classList.remove('to-left');
            if (window.innerWidth > 820 && ul.getBoundingClientRect().right > window.innerWidth - 6) ul.classList.add('to-left');
        }
        document.addEventListener('click', function (e) { if (!e.target.closest('ul.main-menu')) closeC(); });
        document.addEventListener('keydown', function (e) { if (e.key === 'Escape') closeC(); });
        // подсветка раздела текущей страницы (раньше всегда была подсвечена «Doska»)
        var here = location.pathname + location.search;
        var hit = null;
        cmenu.querySelectorAll('li.menu-children ul a').forEach(function (a) {
            var u = a.getAttribute('href') || '';
            if (u.indexOf('http') === 0) return;
            var p = u.split('?')[0], q = u.split('?')[1];
            if (p === location.pathname && (!q || location.search.indexOf(q) >= 0)) hit = a;
        });
        if (hit) {
            cmenu.querySelectorAll(':scope > li.active').forEach(function (li) { li.classList.remove('active'); });
            hit.closest('ul.main-menu > li').classList.add('active');
            hit.classList.add('current');
        }
    }

    // Карточки задач на доске — на телефоне складываются в столбик
    if (location.pathname === '/index.php' || location.pathname === '/')
        document.querySelectorAll('main.page table.table_price, body.classic table.table_price').forEach(function (t) { t.classList.add('task-card'); });
    // Пустая бегущая строка не показывается
    document.querySelectorAll('main.page .marquee').forEach(function (m) { if (!m.textContent.trim()) m.style.display = 'none'; });

    // Широкие таблицы листаются по горизонтали внутри страницы, а не растягивают её
    var main = document.querySelector('main.page') || (body.classList.contains('popup') ? body : null);
    // классическое: только на узких экранах (на компьютере разметка остаётся как в оригинале)
    if (!main && cmenu && window.matchMedia('(max-width: 820px)').matches) main = document.querySelector('table.cl-shell > tbody > tr > td');
    if (main) {
        main.querySelectorAll('table').forEach(function (t) {
            var outer = t.parentElement.closest('table');
            if (outer && main.contains(outer)) return;                          // вложенные не трогаем
            if (t.classList.contains('cl-head') || t.classList.contains('cl-menu')) return;
            if (t.parentElement.classList.contains('table-wrap') || t.parentElement.classList.contains('scroll-x')) return;
            var w = document.createElement('div');
            w.className = 'table-wrap';
            t.parentNode.insertBefore(w, t);
            w.appendChild(t);
        });
    }
})();
