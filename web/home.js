// Home page: three languages and the table of the best drivers (from the game server).
(function () {
  const words = {
    ru: {
      "nav.features": "Возможности", "nav.cars": "Машины", "nav.top": "Рейтинг", "nav.controls": "Управление", "play": "Играть",
      "hero.kicker": "Симулятор такси в браузере",
      "hero.lead": "Большой город с живым движением, светофорами и пешеходами. Начните на Matiz, Nexia или Spark, зарабатывайте на заказах и дорастите до Maybach, Aurus и Rolls-Royce.",
      "hero.play": "Играть бесплатно", "hero.cars": "Смотреть машины",
      "hero.note": "Без установки · компьютер и телефон · русский, o‘zbek, English",
      "features.title": "Что есть в игре",
      "f.city.h": "Большой город", "f.city.p": "14 × 14 улиц с названиями, вокзал, торговые центры, парки, отели и стадион. Нажмите на мини-карту — откроется карта всего города.",
      "f.cars.h": "21 настоящая машина", "f.cars.p": "Старт, комфорт, комфорт+, бизнес и премиум: от Daewoo Matiz и Chevrolet Gentra до Leapmotor, Mercedes-Benz S-Class, Maybach, Aurus и Rolls-Royce. Первая машина — бесплатно.",
      "f.tune.h": "Тюнинг", "f.tune.p": "Цвет кузова, диски, тонировка, двигатель, тормоза и подвеска. Изменения видны сразу и чувствуются на дороге.",
      "f.gift.h": "Подарок за 7 дней", "f.gift.p": "Заходите каждый день и получайте деньги. На седьмой день — Chevrolet Tahoe в гараж.",
      "f.radio.h": "Рация таксиста", "f.radio.p": "Голос диспетчера с помехами сообщает о заказах и событиях. В сетевой игре можно говорить с другими водителями.",
      "f.weather.h": "Погода и время", "f.weather.p": "День и ночь, дождь с дворниками, туман и снег: дороги покрываются снегом, на них видны колеи, а машина скользит.",
      "f.events.h": "События в городе", "f.events.p": "Час пик, футбольные матчи, концерты, распродажи, Новый год и Навруз: больше заказов и выше тариф.",
      "f.online.h": "Сетевая игра", "f.online.p": "Аккаунт с сохранением карьеры, общий город с другими водителями и борьба за клиентов.",
      "gallery.title": "Скриншоты", "g.city": "Город и стадион", "g.cabin": "Вид из салона", "g.snow": "Снег на улицах",
      "g.night": "Ночной город", "g.tuning": "Тюнинг", "g.map": "Карта города",
      "cars.title": "Автопарк", "cars.sub": "Чем выше класс, тем дороже поездки. Новые машины открываются с уровнем.",
      "c.economy": "Старт", "c.comfort": "Комфорт", "c.comfortplus": "Комфорт+", "c.business": "Бизнес", "c.premium": "Премиум",
      "cars.gift": "Chevrolet Tahoe не продаётся — это подарок за 7 дней игры.",
      "top.title": "Лучшие водители", "top.sub": "Заработок в сетевой игре.", "top.name": "Водитель", "top.orders": "Заказы",
      "top.earned": "Заработано", "top.loading": "Загрузка…", "top.empty": "Пока никого нет — станьте первым!",
      "top.sleep": "Сервер просыпается, это занимает до минуты. Обновите страницу чуть позже.",
      "controls.title": "Управление", "k.drive": "руль, газ и тормоз", "k.hand": "ручной тормоз", "k.camera": "камера: салон или сзади", "k.wipers": "дворники", "k.window": "опустить стекло", "k.flash": "мигнуть фарами", "k.help": "вызвать топливо, если бак пуст",
      "k.left": "левый поворотник", "k.hazard": "аварийка", "k.right": "правый поворотник",
      "k.map": "карта города", "k.tune": "тюнинг", "k.radio": "рация вкл/выкл", "k.talk": "говорить по рации (держать)", "k.horn": "сигнал",
      "k.orders": "список заказов", "k.garage": "автосалон", "k.time": "время и погода", "k.fuel": "заправка", "k.reset": "вернуть на дорогу",
      "controls.phone": "На телефоне — руль и педали на экране. Поверните телефон горизонтально.",
      "final.title": "Смена начинается",
      "footer.brands": "Названия и марки автомобилей принадлежат их владельцам. Игра не связана с производителями, логотипов в игре нет.",
      "footer.sound": "Звуки моторов вырезаны из записей (Freesound)", "footer.model": "Nexia 2, S-Class, Maybach, Phantom и Tahoe сделаны на основе 3D-моделей",
      "footer.changed": "с изменениями",
    },
    uz: {
      "nav.features": "Imkoniyatlar", "nav.cars": "Mashinalar", "nav.top": "Reyting", "nav.controls": "Boshqaruv", "play": "O‘ynash",
      "hero.kicker": "Brauzerdagi taksi simulyatori",
      "hero.lead": "Jonli harakat, svetoforlar va piyodalar bilan katta shahar. Matiz, Nexia yoki Sparkda boshlang, buyurtmalardan pul ishlang va Maybach, Aurus va Rolls-Royce’gacha yeting.",
      "hero.play": "Bepul o‘ynash", "hero.cars": "Mashinalarni ko‘rish",
      "hero.note": "O‘rnatish shart emas · kompyuter va telefon · русский, o‘zbek, English",
      "features.title": "O‘yinda nimalar bor",
      "f.city.h": "Katta shahar", "f.city.p": "Nomli 14 × 14 ko‘cha, vokzal, savdo markazlari, bog‘lar, mehmonxonalar va stadion. Mini-xaritani bosing — butun shahar xaritasi ochiladi.",
      "f.cars.h": "21 ta haqiqiy mashina", "f.cars.p": "Start, komfort, komfort+, biznes va premium: Daewoo Matiz va Chevrolet Gentra’dan Leapmotor, Mercedes-Benz S-Class, Maybach, Aurus va Rolls-Royce’gacha. Birinchi mashina — bepul.",
      "f.tune.h": "Tyuning", "f.tune.p": "Kuzov rangi, disklar, tonirovka, dvigatel, tormoz va osma. O‘zgarishlar darhol ko‘rinadi va yo‘lda seziladi.",
      "f.gift.h": "7 kunlik sovg‘a", "f.gift.p": "Har kuni kiring va pul oling. Yettinchi kuni — garajga Chevrolet Tahoe.",
      "f.radio.h": "Taksichi ratsiyasi", "f.radio.p": "Dispetcher shovqinli ovozda buyurtmalar va tadbirlar haqida aytadi. Tarmoq o‘yinida boshqa haydovchilar bilan gaplashish mumkin.",
      "f.weather.h": "Ob-havo va vaqt", "f.weather.p": "Kun va tun, yomg‘ir va tozalagichlar, tuman va qor: yo‘llarni qor qoplaydi, iz qoladi, mashina sirpanadi.",
      "f.events.h": "Shahar tadbirlari", "f.events.p": "Tig‘iz soat, futbol o‘yinlari, konsertlar, chegirmalar, Yangi yil va Navro‘z: ko‘proq buyurtma va yuqori tarif.",
      "f.online.h": "Tarmoq o‘yini", "f.online.p": "Karyera saqlanadigan akkaunt, boshqa haydovchilar bilan umumiy shahar va mijozlar uchun kurash.",
      "gallery.title": "Skrinshotlar", "g.city": "Shahar va stadion", "g.cabin": "Salondan ko‘rinish", "g.snow": "Ko‘chalarda qor",
      "g.night": "Tungi shahar", "g.tuning": "Tyuning", "g.map": "Shahar xaritasi",
      "cars.title": "Avtopark", "cars.sub": "Sinf qancha yuqori bo‘lsa, safar shuncha qimmat. Yangi mashinalar daraja bilan ochiladi.",
      "c.economy": "Start", "c.comfort": "Komfort", "c.comfortplus": "Komfort+", "c.business": "Biznes", "c.premium": "Premium",
      "cars.gift": "Chevrolet Tahoe sotilmaydi — bu 7 kun o‘ynaganlik uchun sovg‘a.",
      "top.title": "Eng yaxshi haydovchilar", "top.sub": "Tarmoq o‘yinidagi daromad.", "top.name": "Haydovchi", "top.orders": "Buyurtmalar",
      "top.earned": "Ishlangan", "top.loading": "Yuklanmoqda…", "top.empty": "Hozircha hech kim yo‘q — birinchi bo‘ling!",
      "top.sleep": "Server uyg‘onmoqda, bu bir daqiqagacha davom etadi. Sahifani birozdan keyin yangilang.",
      "controls.title": "Boshqaruv", "k.drive": "rul, gaz va tormoz", "k.hand": "qo‘l tormozi", "k.camera": "kamera: salon yoki orqa", "k.wipers": "oyna tozalagich", "k.window": "oynani tushirish", "k.flash": "faralarni miltillatish", "k.help": "bak bo‘sh bo‘lsa, yoqilg‘i chaqirish",
      "k.left": "chap burilish chirog‘i", "k.hazard": "avariya chirog‘i", "k.right": "o‘ng burilish chirog‘i",
      "k.map": "shahar xaritasi", "k.tune": "tyuning", "k.radio": "ratsiya yoq/o‘chir", "k.talk": "ratsiyada gapirish (bosib turing)", "k.horn": "signal",
      "k.orders": "buyurtmalar ro‘yxati", "k.garage": "avtosalon", "k.time": "vaqt va ob-havo", "k.fuel": "yoqilg‘i quyish", "k.reset": "yo‘lga qaytarish",
      "controls.phone": "Telefonda rul va pedallar ekranda. Telefonni yotiq holatga buring.",
      "final.title": "Smena boshlanmoqda",
      "footer.brands": "Avtomobil nomlari va markalari egalariga tegishli. O‘yin ishlab chiqaruvchilar bilan bog‘liq emas, o‘yinda logotiplar yo‘q.",
      "footer.sound": "Motor tovushlari shu yozuvlardan kesib olingan (Freesound)", "footer.model": "Nexia 2, S-Class, Maybach, Phantom va Tahoe quyidagi 3D-modellar asosida qilingan:",
      "footer.changed": "o‘zgartirilgan",
    },
    en: {
      "nav.features": "Features", "nav.cars": "Cars", "nav.top": "Top drivers", "nav.controls": "Controls", "play": "Play",
      "hero.kicker": "A taxi simulator in your browser",
      "hero.lead": "A big city with live traffic, traffic lights and pedestrians. Start in a Matiz, a Nexia or a Spark, earn from fares and work your way up to a Maybach, an Aurus or a Rolls-Royce.",
      "hero.play": "Play for free", "hero.cars": "See the cars",
      "hero.note": "Nothing to install · computer and phone · русский, o‘zbek, English",
      "features.title": "What is in the game",
      "f.city.h": "A big city", "f.city.p": "14 × 14 named streets, a railway station, malls, parks, hotels and a stadium. Tap the minimap to open the map of the whole city.",
      "f.cars.h": "21 real cars", "f.cars.p": "Start, comfort, comfort+, business and premium: from the Daewoo Matiz and Chevrolet Gentra to Leapmotor, the Mercedes-Benz S-Class, Maybach, Aurus and Rolls-Royce. Your first car is free.",
      "f.tune.h": "Tuning", "f.tune.p": "Paint, rims, window tint, engine, brakes and suspension. You see the change at once and feel it on the road.",
      "f.gift.h": "A 7-day present", "f.gift.p": "Come back every day for money. On the seventh day a Chevrolet Tahoe joins your garage.",
      "f.radio.h": "Taxi radio", "f.radio.p": "A crackling dispatcher tells you about orders and events. Online, you can talk to the other drivers.",
      "f.weather.h": "Weather and time", "f.weather.p": "Day and night, rain with wipers, fog and snow: the streets turn white, wheels leave tracks and the car slides.",
      "f.events.h": "City events", "f.events.p": "Rush hour, football matches, concerts, sales, New Year and Navruz: more orders and higher fares.",
      "f.online.h": "Online play", "f.online.p": "An account that keeps your career, a shared city with other drivers and a race for every client.",
      "gallery.title": "Screenshots", "g.city": "The city and the stadium", "g.cabin": "From the driver's seat", "g.snow": "Snow in the streets",
      "g.night": "The city at night", "g.tuning": "Tuning", "g.map": "The city map",
      "cars.title": "The fleet", "cars.sub": "The higher the class, the higher the fare. New cars unlock as you level up.",
      "c.economy": "Start", "c.comfort": "Comfort", "c.comfortplus": "Comfort+", "c.business": "Business", "c.premium": "Premium",
      "cars.gift": "The Chevrolet Tahoe is not for sale: it is the present for playing seven days.",
      "top.title": "Top drivers", "top.sub": "Money earned in online play.", "top.name": "Driver", "top.orders": "Orders",
      "top.earned": "Earned", "top.loading": "Loading…", "top.empty": "Nobody yet: be the first!",
      "top.sleep": "The server is waking up, which takes up to a minute. Reload the page a little later.",
      "controls.title": "Controls", "k.drive": "steer, accelerate and brake", "k.hand": "handbrake", "k.camera": "camera: cabin or behind", "k.wipers": "wipers", "k.window": "driver's window", "k.flash": "flash the headlights", "k.help": "call for fuel when the tank is empty",
      "k.left": "left turn signal", "k.hazard": "hazard lights", "k.right": "right turn signal",
      "k.map": "city map", "k.tune": "tuning", "k.radio": "radio on/off", "k.talk": "talk on the radio (hold)", "k.horn": "horn",
      "k.orders": "order list", "k.garage": "dealership", "k.time": "time and weather", "k.fuel": "refuel", "k.reset": "back on the road",
      "controls.phone": "On a phone the wheel and pedals are on the screen. Turn your phone sideways.",
      "final.title": "Your shift starts now",
      "footer.brands": "Car names and makes belong to their owners. The game is not affiliated with the makers and shows no logos.",
      "footer.sound": "Engine sounds are cut from these recordings (Freesound)", "footer.model": "Nexia 2, S-Class, Maybach, Phantom and Tahoe are based on the 3D models",
      "footer.changed": "modified",
    },
  };

  let language = "ru", board = null;
  try { language = localStorage.getItem("taxi.lang") || ""; } catch (e) { language = ""; }
  if (!words[language]) {
    const browser = (navigator.language || "ru").slice(0, 2);
    language = words[browser] ? browser : "en";
  }

  function t(key) { return words[language][key] || words.ru[key] || ""; }

  function apply() {
    document.documentElement.lang = language;
    document.querySelectorAll("[data-t]").forEach(el => { el.textContent = t(el.dataset.t); });
    document.querySelectorAll(".langs button").forEach(b => b.classList.toggle("on", b.dataset.lang === language));
    if (board) show(board); else if (board === false) message("top.sleep");
  }

  document.querySelectorAll(".langs button").forEach(b => b.addEventListener("click", () => {
    language = b.dataset.lang;
    try { localStorage.setItem("taxi.lang", language); } catch (e) { /* private window */ }
    apply();
  }));

  const body = document.getElementById("board");
  const money = n => "$" + Math.round(n).toLocaleString(language === "en" ? "en-US" : "ru-RU");

  function message(key) {
    body.innerHTML = "";
    const row = body.insertRow(), cell = row.insertCell();
    cell.colSpan = 4;
    cell.className = "wait";
    cell.textContent = t(key);
  }

  function show(list) {
    if (!list.length) { message("top.empty"); return; }
    body.innerHTML = "";
    list.forEach((d, k) => {
      const row = body.insertRow();
      [String(k + 1), d.name, String(d.orders), money(d.earned)].forEach(v => { row.insertCell().textContent = v; });
    });
  }

  apply();
  const server = window.TAXI_SERVER;
  if (server) {
    const stop = new AbortController();
    const timer = setTimeout(() => stop.abort(), 70000);
    fetch(server.replace(/\/$/, "") + "/api/top", { signal: stop.signal })
      .then(r => { if (!r.ok) throw new Error(r.status); return r.json(); })
      .then(data => { board = data.top || []; show(board); })
      .catch(() => { board = false; message("top.sleep"); })
      .finally(() => clearTimeout(timer));
  } else {
    board = false;
    message("top.sleep");
  }
})();
