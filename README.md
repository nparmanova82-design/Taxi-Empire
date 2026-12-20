# Taxi Empire 3D

Симулятор такси в большом городе: живой трафик, светофоры, пешеходы, заказы, погода и смена дня и ночи.
Игра работает **в браузере**, на **Windows** и **Android**. Языки: русский, o‘zbekcha, English.

| | |
|---|---|
| ![Город днём](Docs/day.jpg) | ![Салон и дворники](Docs/cabin.jpg) |
| ![Ночной дождь](Docs/night.jpg) | ![Город сверху](Docs/city.jpg) |

## Запуск на Render

Готовая браузерная версия лежит в папке `web`, собирать на сервере ничего не нужно.

1. Войдите на [dashboard.render.com](https://dashboard.render.com) и нажмите **New → Blueprint**.
2. Нажмите **Connect** рядом с репозиторием `Taxi-Empire`.
3. Введите любое имя и нажмите **Deploy Blueprint**. Настройки Render возьмёт из файла `render.yaml`.
4. Через минуту появится ссылка вида `https://taxi-empire-….onrender.com`. По ней игра открывается у любого человека.

Без Blueprint: **New → Static Site**, выберите репозиторий, в поле **Publish Directory** укажите `web`, поле **Build Command** оставьте пустым.

Проверить на своём компьютере: `python -m http.server 8080 --directory web`, затем откройте `http://localhost:8080`.

## Управление

| Клавиша | Действие | Клавиша | Действие |
|---|---|---|---|
| W A S D | газ, руль, тормоз | Tab | заказы |
| Пробел | ручник | T | время и погода |
| C | камера / салон | F | заправка у колонок |
| V | дворники | R | вернуть на дорогу |
| L | фары | H | гудок |
| Q / E | поворотники | Esc | пауза и настройки |

На телефоне руль и педали появляются на экране.

## Что где лежит

| Папка | Содержимое |
|---|---|
| `web` | готовая игра для браузера |
| `TaxiEmpire3D` | проект Unity 6000.7.1f1 (URP, C#) |
| `Blender` | модели машин, людей и города и скрипты, которые их строят |
| `Tools` | генераторы текстур и значков |

В Unity: **Taxi Empire → Rebuild City_Capital scene** пересобирает сцену, **Build browser version** обновляет папку `web`,
**Build Windows version** и **Build Android APK** делают остальные версии. Тесты: **Window → General → Test Runner → PlayMode**.

Все машины и марки вымышленные.
Шрифт — Liberation Sans, лицензия SIL OFL 1.1 (`TaxiEmpire3D/Assets/Art/Fonts`).
