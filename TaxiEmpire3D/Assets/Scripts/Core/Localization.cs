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
            ["help.keys"] = new[]
            {
                "W A S D — езда     Пробел — ручник     C — камера     мышь — осмотреться\nV — дворники     L — фары     Q / E — поворотники     H — сигнал\nTab — заказы     T — время и погода     F — заправка     R — вернуть на дорогу\nF1 — подсказка     F11 — весь экран     Esc — пауза",
                "W A S D — drive     Space — handbrake     C — camera     mouse — look around\nV — wipers     L — headlights     Q / E — turn signals     H — horn\nTab — orders     T — time and weather     F — refuel     R — back on the road\nF1 — help     F11 — full screen     Esc — pause",
                "W A S D — haydash     Probel — qo‘l tormozi     C — kamera     sichqoncha — atrofga qarash\nV — tozalagich     L — faralar     Q / E — burilish chiroqlari     H — signal\nTab — buyurtmalar     T — vaqt va ob-havo     F — yoqilg‘i     R — yo‘lga qaytarish\nF1 — yordam     F11 — to‘liq ekran     Esc — pauza",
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
