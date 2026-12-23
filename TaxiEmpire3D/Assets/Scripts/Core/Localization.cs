using System.Collections.Generic;
using UnityEngine;

namespace TaxiEmpire.Core
{
    public enum Language { Russian, English, Uzbek }

    /// <summary>Interface strings in Russian, English and Uzbek.</summary>
    public static class Localization
    {
        private static readonly Dictionary<string, string[]> Table = new()
        {
            //                        ru                        en                   uz
            ["hud.kmh"] = new[] { "км/ч", "km/h", "km/soat" },
            ["pause.title"] = new[] { "Пауза", "Paused", "Pauza" },
            ["pause.resume"] = new[] { "Продолжить", "Resume", "Davom etish" },
            ["pause.recover"] = new[] { "Вернуть машину на дорогу", "Put car back on the road", "Mashinani yo‘lga qaytarish" },
            ["settings.sensitivity"] = new[] { "Чувствительность руля", "Steering sensitivity", "Rul sezgirligi" },
            ["settings.volume"] = new[] { "Громкость", "Volume", "Ovoz balandligi" },
            ["settings.scheme"] = new[] { "Управление", "Controls", "Boshqaruv" },
            ["settings.graphics"] = new[] { "Графика", "Graphics", "Grafika" },
            ["settings.language"] = new[] { "Язык", "Language", "Til" },
            ["scheme.wheel"] = new[] { "Руль", "Wheel", "Rul" },
            ["scheme.arrows"] = new[] { "Стрелки", "Arrows", "Strelkalar" },
            ["graphics.low"] = new[] { "Низкая", "Low", "Past" },
            ["graphics.medium"] = new[] { "Средняя", "Medium", "O‘rta" },
            ["graphics.high"] = new[] { "Высокая", "High", "Yuqori" },
            ["language.name"] = new[] { "Русский", "English", "O‘zbekcha" },
            ["settings.touch"] = new[] { "Кнопки на экране", "On-screen controls", "Ekrandagi tugmalar" },
            ["pause.quit"] = new[] { "Выйти из игры", "Quit game", "O‘yindan chiqish" },
            ["common.on"] = new[] { "Вкл.", "On", "Yoqilgan" },
            ["common.off"] = new[] { "Выкл.", "Off", "O‘chirilgan" },
            ["common.ok"] = new[] { "Хорошо", "OK", "Yaxshi" },
            ["common.close"] = new[] { "Закрыть", "Close", "Yopish" },
            ["unit.km"] = new[] { "км", "km", "km" },
            ["unit.m"] = new[] { "м", "m", "m" },
            ["unit.min"] = new[] { "мин", "min", "daq" },

            ["env.title"] = new[] { "Время и погода", "Time and weather", "Vaqt va ob-havo" },
            ["env.time"] = new[] { "Время суток", "Time of day", "Kun vaqti" },
            ["env.flow"] = new[] { "Время идёт само", "Time passes", "Vaqt o‘zi o‘tadi" },
            ["env.auto"] = new[] { "Погода меняется сама", "Weather changes by itself", "Ob-havo o‘zi o‘zgaradi" },
            ["weather.clear"] = new[] { "Ясно", "Clear", "Ochiq" },
            ["weather.cloudy"] = new[] { "Облачно", "Cloudy", "Bulutli" },
            ["weather.rain"] = new[] { "Дождь", "Rain", "Yomg‘ir" },
            ["weather.fog"] = new[] { "Туман", "Fog", "Tuman" },

            ["hud.level"] = new[] { "Уровень", "Level", "Daraja" },
            ["order.free"] = new[] { "Свободен", "Available", "Bo‘sh" },
            ["order.offers"] = new[] { "Заказы", "Orders", "Buyurtmalar" },
            ["order.open"] = new[] { "Смотреть заказы", "View orders", "Buyurtmalarni ko‘rish" },
            ["order.none"] = new[] { "Ищем новые заказы…", "Looking for new orders…", "Yangi buyurtmalar qidirilmoqda…" },
            ["order.accept"] = new[] { "Принять", "Accept", "Qabul qilish" },
            ["order.cancel"] = new[] { "Отменить заказ", "Cancel order", "Buyurtmani bekor qilish" },
            ["order.pickup"] = new[] { "Забрать пассажира", "Pick up passenger", "Yo‘lovchini olish" },
            ["order.boarding"] = new[] { "Пассажир садится", "Passenger is getting in", "Yo‘lovchi o‘tirmoqda" },
            ["order.driving"] = new[] { "Везём пассажира", "Passenger on board", "Yo‘lovchi mashinada" },
            ["order.to_client"] = new[] { "до клиента", "to client", "mijozgacha" },
            ["order.trip"] = new[] { "поездка", "trip", "safar" },
            ["order.late"] = new[] { "опоздание", "late", "kechikish" },
            ["order.stop_here"] = new[] { "Остановитесь у обочины", "Stop at the kerb", "Yo‘l chetida to‘xtang" },
            ["class.economy"] = new[] { "Эконом", "Economy", "Ekonom" },
            ["class.comfort"] = new[] { "Комфорт", "Comfort", "Komfort" },
            ["class.business"] = new[] { "Бизнес", "Business", "Biznes" },
            ["class.station"] = new[] { "Вокзал", "Station", "Vokzal" },
            ["class.urgent"] = new[] { "Срочный", "Urgent", "Shoshilinch" },
            ["place.station"] = new[] { "Вокзал", "Railway station", "Temir yo‘l vokzali" },
            ["place.mall"] = new[] { "Торговый центр", "Shopping mall", "Savdo markazi" },
            ["place.hotel"] = new[] { "Гостиница", "Hotel", "Mehmonxona" },
            ["place.park"] = new[] { "Парк", "Park", "Istirohat bog‘i" },
            ["place.office"] = new[] { "Бизнес-центр", "Business centre", "Biznes markaz" },
            ["place.fuel"] = new[] { "Заправка", "Petrol station", "Yoqilg‘i shoxobchasi" },

            ["result.title"] = new[] { "Поездка завершена", "Trip completed", "Safar yakunlandi" },
            ["result.fare"] = new[] { "Оплата", "Fare", "To‘lov" },
            ["result.tip"] = new[] { "Чаевые", "Tip", "Choychaqa" },
            ["result.xp"] = new[] { "Опыт", "Experience", "Tajriba" },
            ["service.fill"] = new[] { "Полный бак", "Fill the tank", "Bakni to‘ldirish" },
            ["service.stop"] = new[] { "Остановить заправку", "Stop filling", "To‘xtatish" },
            ["service.repair"] = new[] { "Ремонт", "Repair", "Ta’mirlash" },

            ["notice.red_light"] = new[] { "Проезд на красный!", "You ran a red light!", "Qizil chiroqda o‘tdingiz!" },
            ["notice.pedestrian"] = new[] { "Вы задели пешехода!", "You hit a pedestrian!", "Piyodani turtib yubordingiz!" },
            ["notice.cancelled"] = new[] { "Заказ отменён", "Order cancelled", "Buyurtma bekor qilindi" },
            ["notice.client_left"] = new[] { "Клиент не дождался", "The client did not wait", "Mijoz kutmadi" },
            ["notice.no_money"] = new[] { "Не хватает денег", "Not enough money", "Pul yetarli emas" },
            ["notice.wipers"] = new[] { "Дождь: включите дворники", "Rain: turn on the wipers", "Yomg‘ir: tozalagichni yoqing" },
            ["notice.low_fuel"] = new[] { "Мало топлива: заправка отмечена на карте", "Low fuel: stations are marked on the map", "Yoqilg‘i kam: shoxobcha xaritada belgilangan" },
            ["notice.level"] = new[] { "Новый уровень", "New level", "Yangi daraja" },
            ["notice.fine"] = new[] { "Штраф", "Fine", "Jarima" },

            ["pause.menu"] = new[] { "Главное меню", "Main menu", "Bosh menyu" },
            ["class.vip"] = new[] { "VIP", "VIP", "VIP" },
            ["order.need_class"] = new[] { "Нужна машина класса «{0}»", "Needs a {0} class car", "«{0}» toifali mashina kerak" },
            ["notice.taken"] = new[] { "Клиента забрал другой водитель", "Another driver got the client", "Mijozni boshqa haydovchi olib ketdi" },
            ["notice.need_class"] = new[] { "Этот клиент ездит только на машинах классом выше", "This client rides only in a higher class car", "Bu mijoz faqat yuqoriroq toifadagi mashinada yuradi" },
            ["notice.not_paid"] = new[] { "Сервер не засчитал поездку", "The server did not count this trip", "Server bu safarni hisoblamadi" },
            ["vclass.economy"] = new[] { "Эконом", "Economy", "Ekonom" },
            ["vclass.comfort"] = new[] { "Комфорт", "Comfort", "Komfort" },
            ["vclass.business"] = new[] { "Бизнес", "Business", "Biznes" },
            ["vclass.premium"] = new[] { "Премиум", "Premium", "Premium" },
            ["vclass.suv"] = new[] { "Внедорожник", "SUV", "Yo‘ltanlamas" },
            ["vclass.luxury"] = new[] { "Люкс", "Luxury", "Lyuks" },
            ["garage.title"] = new[] { "Автосалон", "Car dealership", "Avtosalon" },
            ["garage.stats"] = new[] { "{0} км/ч  ·  {1} л.с.  ·  0–100 за {2} с  ·  бак {3} л", "{0} km/h  ·  {1} hp  ·  0–100 in {2} s  ·  {3} l tank", "{0} km/soat  ·  {1} o.k.  ·  0–100: {2} s  ·  bak {3} l" },
            ["garage.buy"] = new[] { "Купить", "Buy", "Sotib olish" },
            ["garage.choose"] = new[] { "Выбрать", "Choose", "Tanlash" },
            ["garage.chosen"] = new[] { "Ваша машина", "Your car", "Sizning mashinangiz" },
            ["garage.from_level"] = new[] { "С уровня {0}", "From level {0}", "{0}-darajadan" },
            ["garage.bought"] = new[] { "Поздравляем с покупкой: {0}!", "Congratulations on your new {0}!", "Xarid muborak: {0}!" },
            ["garage.stop_first"] = new[] { "Сменить машину можно на стоянке, без пассажира", "Stop and finish the trip to change cars", "Mashinani almashtirish uchun to‘xtang va safarni tugating" },
            ["garage.tab.0"] = new[] { "Эконом", "Economy", "Ekonom" },
            ["garage.tab.1"] = new[] { "Комфорт", "Comfort", "Komfort" },
            ["garage.tab.2"] = new[] { "Бизнес", "Business", "Biznes" },
            ["garage.tab.3"] = new[] { "Премиум", "Premium", "Premium" },
            ["garage.first_title"] = new[] { "Выберите первую машину — бесплатно", "Pick your first car — it's free", "Birinchi mashinangizni tanlang — bepul" },
            ["garage.take_free"] = new[] { "Взять бесплатно", "Take it for free", "Bepul olish" },
            ["garage.first_taken"] = new[] { "Отличный выбор: {0}! Удачной смены", "Great choice: {0}! Have a good shift", "Ajoyib tanlov: {0}! Ishingiz omadli bo‘lsin" },
            ["garage.gift_only"] = new[] { "Подарок за 7 дней", "7-day gift", "7 kunlik sovg‘a" },
            ["garage.clients.0"] = new[] { "Клиенты: эконом", "Clients: economy", "Mijozlar: ekonom" },
            ["garage.clients.1"] = new[] { "Клиенты: эконом и комфорт", "Clients: economy and comfort", "Mijozlar: ekonom va komfort" },
            ["garage.clients.2"] = new[] { "Клиенты: до бизнес-класса", "Clients: up to business class", "Mijozlar: biznes toifagacha" },
            ["garage.clients.3"] = new[] { "Клиенты: все, включая VIP", "Clients: all, including VIP", "Mijozlar: barchasi, VIP ham" },
            ["garage.clients.4"] = new[] { "Клиенты: все, включая VIP", "Clients: all, including VIP", "Mijozlar: barchasi, VIP ham" },
            ["menu.subtitle"] = new[] { "Таксопарк в большом городе", "Your taxi company in a big city", "Katta shahardagi taksi kompaniyangiz" },
            ["menu.login_title"] = new[] { "Вход в аккаунт", "Log in", "Hisobga kirish" },
            ["menu.register_title"] = new[] { "Новый аккаунт", "New account", "Yangi hisob" },
            ["menu.name"] = new[] { "Ник (3–16 символов)", "Nickname (3–16 characters)", "Taxallus (3–16 belgi)" },
            ["menu.password"] = new[] { "Пароль (от 6 символов)", "Password (6 or more characters)", "Parol (kamida 6 belgi)" },
            ["menu.login"] = new[] { "Войти", "Log in", "Kirish" },
            ["menu.register"] = new[] { "Зарегистрироваться", "Create account", "Ro‘yxatdan o‘tish" },
            ["menu.no_account"] = new[] { "Нет аккаунта? Регистрация", "No account? Sign up", "Hisob yo‘qmi? Ro‘yxatdan o‘ting" },
            ["menu.have_account"] = new[] { "Уже есть аккаунт? Войти", "Have an account? Log in", "Hisobingiz bormi? Kiring" },
            ["menu.guest"] = new[] { "Играть без аккаунта (только одиночная игра)", "Play without an account (single player only)", "Hisobsiz o‘ynash (faqat yakka o‘yin)" },
            ["menu.hello"] = new[] { "Вы вошли как {0}", "Logged in as {0}", "Siz {0} sifatida kirdingiz" },
            ["menu.single"] = new[] { "Одиночная игра", "Single player", "Yakka o‘yin" },
            ["menu.multi"] = new[] { "Мультиплеер: борьба за заказы", "Multiplayer: race for clients", "Multipleer: buyurtmalar uchun kurash" },
            ["menu.logout"] = new[] { "Выйти из аккаунта", "Log out", "Hisobdan chiqish" },
            ["menu.checking"] = new[] { "Проверяем аккаунт…", "Checking your account…", "Hisob tekshirilmoqda…" },
            ["menu.connecting"] = new[] { "Подключаемся к серверу…", "Connecting to the server…", "Serverga ulanmoqda…" },
            ["menu.joining"] = new[] { "Заходим в общий город…", "Joining the shared city…", "Umumiy shaharga kirilmoqda…" },
            ["menu.waking"] = new[] { "Сервер просыпается, это бывает до минуты…", "The server is waking up, this can take a minute…", "Server uyg‘onmoqda, bu bir daqiqagacha cho‘zilishi mumkin…" },
            ["menu.registered"] = new[] { "Аккаунт создан. Выберите режим игры", "Account created. Choose how to play", "Hisob yaratildi. O‘yin turini tanlang" },
            ["menu.welcome_back"] = new[] { "С возвращением! Выберите режим игры", "Welcome back! Choose how to play", "Qaytganingizdan xursandmiz! O‘yin turini tanlang" },
            ["menu.logged_out"] = new[] { "Вы вышли из аккаунта", "You have logged out", "Hisobdan chiqdingiz" },
            ["menu.cloud"] = new[] { "Прогресс хранится на сервере и доступен с любого устройства", "Progress is kept on the server, on any device", "Yutuqlar serverda saqlanadi, istalgan qurilmada ochiladi" },
            ["net.name_taken"] = new[] { "Этот ник уже занят", "This nickname is taken", "Bu taxallus band" },
            ["net.wrong_login"] = new[] { "Неверный ник или пароль", "Wrong nickname or password", "Taxallus yoki parol noto‘g‘ri" },
            ["net.bad_name"] = new[] { "Ник: от 3 до 16 букв, цифр, пробелов, - _ .", "Nickname: 3 to 16 letters, digits, spaces, - _ .", "Taxallus: 3–16 ta harf, raqam, bo‘shliq, - _ ." },
            ["net.bad_password"] = new[] { "Пароль должен быть не короче 6 символов", "The password needs at least 6 characters", "Parol kamida 6 belgidan iborat bo‘lsin" },
            ["net.slow_down"] = new[] { "Слишком много попыток. Подождите 10 минут", "Too many tries. Wait 10 minutes", "Urinishlar juda ko‘p. 10 daqiqa kuting" },
            ["net.offline"] = new[] { "Сервер недоступен. Попробуйте позже или играйте без аккаунта", "The server cannot be reached. Try later or play without an account", "Server javob bermayapti. Keyinroq urining yoki hisobsiz o‘ynang" },
            ["net.error"] = new[] { "Что-то пошло не так. Попробуйте ещё раз", "Something went wrong. Please try again", "Nimadir xato ketdi. Qayta urinib ko‘ring" },
            ["net.login"] = new[] { "Войдите в аккаунт ещё раз", "Please log in again", "Hisobga qaytadan kiring" },
            ["net.lost"] = new[] { "Связь с общим городом потеряна", "Lost the connection to the shared city", "Umumiy shahar bilan aloqa uzildi" },
            ["net.elsewhere"] = new[] { "Этот аккаунт зашёл в игру с другого устройства", "This account joined from another device", "Bu hisob boshqa qurilmadan kirdi" },
            ["online.title"] = new[] { "Общий город №{0}  ·  водителей: {1}", "Shared city #{0}  ·  drivers: {1}", "Umumiy shahar №{0}  ·  haydovchilar: {1}" },
            ["online.empty"] = new[] { "Пока никто не заработал. Будьте первым!", "Nobody has earned yet. Be the first!", "Hali hech kim ishlamadi. Birinchi bo‘ling!" },
            ["online.taken_by"] = new[] { "{0} успел к клиенту первым", "{0} got to the client first", "{0} mijozga birinchi yetib keldi" },
            ["help.keys"] = new[]
            {
                "W A S D — езда     Пробел — ручник     C — камера     мышь — осмотреться\nV — дворники     L — фары     Q / E — поворотники     H — сигнал\nTab — заказы     G — автосалон     T — время и погода     F — заправка     R — вернуть на дорогу\nF1 — подсказка     F11 — весь экран     Esc — пауза",
                "W A S D — drive     Space — handbrake     C — camera     mouse — look around\nV — wipers     L — headlights     Q / E — turn signals     H — horn\nTab — orders     G — dealership     T — time and weather     F — refuel     R — back on the road\nF1 — help     F11 — full screen     Esc — pause",
                "W A S D — haydash     Probel — qo‘l tormozi     C — kamera     sichqoncha — atrofga qarash\nV — tozalagich     L — faralar     Q / E — burilish chiroqlari     H — signal\nTab — buyurtmalar     G — avtosalon     T — vaqt va ob-havo     F — yoqilg‘i     R — yo‘lga qaytarish\nF1 — yordam     F11 — to‘liq ekran     Esc — pauza",
            },
        };

        public static Language SystemLanguage => Application.systemLanguage switch
        {
            UnityEngine.SystemLanguage.Russian => Language.Russian,
            UnityEngine.SystemLanguage.English => Language.English,
            _ => Language.Russian,
        };

        public static string Distance(float metres) => metres < 950f
            ? Mathf.Max(0, Mathf.RoundToInt(metres / 10f) * 10) + " " + Get("unit.m")
            : (metres / 1000f).ToString("0.0") + " " + Get("unit.km");

        /// <summary>m:ss, with a word when the time is already up.</summary>
        public static string Duration(float seconds)
        {
            int s = Mathf.Abs(Mathf.RoundToInt(seconds));
            string text = s / 60 + ":" + (s % 60).ToString("00");
            return seconds < 0f ? Get("order.late") + " " + text : text;
        }

        public static string Get(string key) =>
            Table.TryGetValue(key, out string[] row) ? row[(int)GameSettings.Language] : key;
    }
}
