// Запускать в консоли браузера (F12 → Console) на странице https://shafran.fdash.uz/users.php (под своим входом).
// Ничего на сайте не меняет: читает таблицу и скачивает файл users.json. Файл содержит пароли — после загрузки удалите его.
(function () {
  var t = Array.from(document.querySelectorAll('table')).sort(function (a, b) { return b.rows.length - a.rows.length; })[0];
  var txt = function (c) { return c ? c.textContent.replace(/\s+/g, ' ').trim() : ''; };
  var rows = Array.from(t.rows).slice(1).map(function (r) {
    var c = r.cells, idInput = r.querySelector('input[name="id"]');
    return {
      id: +(idInput ? idInput.value : txt(c[0])), login: txt(c[1]), name: txt(c[2]), place: txt(c[3]), position: txt(c[4]),
      status: txt(c[5]), mode: txt(c[6]), rating: txt(c[7]), salary: txt(c[8]), phone: txt(c[9]), level: txt(c[10]),
      active: txt(c[11]), birth: txt(c[12]), gender: txt(c[13]), telegram: txt(c[14]), nail: txt(c[15]), pass: txt(c[16]), extra: txt(c[17])
    };
  }).filter(function (x) { return x.id > 0 && x.login; });
  var a = document.createElement('a');
  a.href = URL.createObjectURL(new Blob([JSON.stringify(rows)], { type: 'application/json' }));
  a.download = 'users.json'; document.body.appendChild(a); a.click(); a.remove();
  console.log('users.json: ' + rows.length + ' ta foydalanuvchi');
})();
