# Multi-Currency Ledger API

Мультивалютний фінансовий гаманець та облік операцій (ASP.NET Core + EF Core SQLite + Vanilla JS Frontend), розроблений у межах курсової роботи з дисципліни **«Мережні інформаційні технології»**.

- **Автор:** Дякунчак Мирослав Юрійович, група КІСК-12
- **Веб-інтерфейс (HTTPS):** `https://myroslav-diakunchak.politechlinux.webuniverseua.com`
- **API-сервіс (HTTPS):** `https://api.myroslav-diakunchak.politechlinux.webuniverseua.com`

## Архітектура та технології

- **Backend:** C# / ASP.NET Core (.NET 10) MVC controllers, EF Core + SQLite (`ledger.db`).
- **Frontend:** Статичний SPA-дашборд (`HTML5`, `CSS3`, `Vanilla JS`) без зовнішніх збірок, обслуговується напряму Nginx.
- **Зовнішнє джерело даних:** Офіційний JSON API курсів валют НБУ (`https://bank.gov.ua/NBUStatService/v1/statdirectory/exchange?json`) з дворівневим кешуванням (`IMemoryCache` + таблиця `CachedRates` у SQLite для автономної роботи при недоступності НБУ).
- **Безпека та моніторинг:**
  - Автентифікація за заголовком `X-API-Key` (`401 Unauthorized`).
  - Фіксований Rate Limiting на кожен API-ключ (`429 Too Many Requests`).
  - Журналювання всіх вхідних запитів у таблицю `RequestLogs`.
  - Публічні службові ендпоінти `/health`, `/version` (із автоматичним хешем Git-коміту) та `/endpoints` (+ Swagger UI).
  - CORS дозволяє production frontend та локальні origins `http://localhost:*` і `http://127.0.0.1:*`.

## Карта ендпоінтів

| Група | Метод | Шлях | Доступ | Опис |
| :--- | :--- | :--- | :--- | :--- |
| Службові | `GET` | `/health` | Публічний | Перевірка стану API та SQLite |
| Службові | `GET` | `/version` | Публічний | Статична версія (`1.0.0`) + хеш Git-коміту |
| Службові | `GET` | `/about` | Публічний | Інформація про студента, групу, курс і проєкт |
| Службові | `GET` | `/endpoints` | Публічний | Динамічна карта всіх ендпоінтів |
| Гаманці | `GET` | `/api/wallets` | `X-API-Key` | Список гаманців із балансами та лімітами |
| Гаманці | `GET` | `/api/wallets/{id}` | `X-API-Key` | Деталі гаманця та витрати за місяць |
| Гаманці | `POST` | `/api/wallets` | `X-API-Key` | Створення нового валютного гаманця |
| Гаманці | `PUT` | `/api/wallets/{id}` | `X-API-Key` | Оновлення назви або статусу гаманця |
| Гаманці | `DELETE` | `/api/wallets/{id}` | `X-API-Key` | Закриття гаманця (`409`, якщо баланс != 0) |
| Ліміти | `GET` | `/api/limits` | `X-API-Key` | Список правил лімітів витрат |
| Ліміти | `POST` | `/api/limits` | `X-API-Key` | Створення місячного ліміту для гаманця |
| Ліміти | `PUT` | `/api/limits/{id}` | `X-API-Key` | Зміна ліміту витрат |
| Ліміти | `DELETE` | `/api/limits/{id}` | `X-API-Key` | Видалення ліміту |
| Операції | `POST` | `/api/operations/deposit` | `X-API-Key` | Поповнення (підтримка `Idempotency-Key`) |
| Операції | `POST` | `/api/operations/withdraw` | `X-API-Key` | Списання з перевіркою балансу та лімітів |
| Операції | `POST` | `/api/operations/exchange` | `X-API-Key` | Атомарний обмін валют за курсом НБУ |
| Аналітика | `GET` | `/api/operations` | `X-API-Key` | Історія операцій із фільтрацією |
| Аналітика | `GET` | `/api/rates` | `X-API-Key` | Актуальні курси НБУ (`NBU_LIVE` / `DB_CACHE`) |
| Аналітика | `GET` | `/api/portfolio/summary` | `X-API-Key` | Загальний баланс портфеля у вибраній валюті |
| Аудит | `GET` | `/api/audit/logs` | `X-API-Key` | Журнал останніх 50 запитів до API |
