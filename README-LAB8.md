# Лабораторная работа № 8

Проект: туристические поездки (вариант № 15).

## Запуск

Скопируйте `.env.example` в `.env` и задайте пароль пользователя `sa`:

```powershell
Copy-Item .env.example .env
docker compose up --build
```

Сервер доступен на хосте по адресу `127.0.0.1:5000`.
Для запуска клиента используйте переменные окружения при необходимости:

```powershell
$env:SERVER_HOST="127.0.0.1"
$env:SERVER_PORT="5000"
dotnet run --project Client
```

## Основные команды

```powershell
docker compose ps
docker compose logs -f server
docker logs touristtrips-server-1
docker compose stop server
docker compose start server
docker compose down
docker compose down -v
docker images
```

## Проверка хранилища

```powershell
docker compose exec primary-db /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "$env:MSSQL_SA_PASSWORD" -C -Q "USE RIOT; SELECT COUNT(*) FROM Tours"
```

В Compose используются два контейнера SQL Server: `primary-db` и `replica-db`, общая сеть `tourist-network` и два именованных volume для сохранения данных.
