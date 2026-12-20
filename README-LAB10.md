# Лабораторная работа № 10 — CI/CD

Проект: туристические поездки, вариант № 15. Проверочная операция: создание
бронирования и его отмена.

## Jenkins Pipeline

`Jenkinsfile` рассчитан на Windows-агент Jenkins с установленными .NET SDK 8,
Git, Docker CLI и `kubectl`. Задание создается как **Pipeline** с источником
**Pipeline script from SCM**; укажите Git-репозиторий проекта, ветку и путь
`Jenkinsfile`. После добавления remote укажите его URL в настройках Jenkins;
для закрытого репозитория также добавьте учётные данные SCM.

Этапы pipeline:

1. `Checkout` — получает исходный код через `checkout scm`.
2. `Restore` и `Build` — восстанавливают пакеты и собирают решение в Release.
3. `Test` — запускает тестовый проект и сохраняет TRX в Jenkins artifacts.
   Набор включает SQLite-интеграционные тесты; отдельная проверка в
   `SynchronizationTests` подтверждает создание бронирования, отмену и
   восстановление свободного места.
4. `Package` — публикует сервер в `1/publish`, затем собирает Docker-образ
   `riot-server:<номер сборки Jenkins>` из имеющегося `Dockerfile`.
5. `Deploy` — обновляет `deployment/riot-server`, дожидается rollout и
   показывает Deployment и Pods. При выборе `minikube` в параметре сборки
   перед обновлением выполняется `minikube image load`; для Docker Desktop
   используется общий локальный Docker image store.
6. `Verify` — открывает временный port-forward к Service и отправляет 100
   проверочных запросов; ошибка подключения или ответа завершает Pipeline
   ошибкой. Port-forward завершается после проверки.

Сбой обязательного этапа останавливает последующие этапы. Для Jenkins должны
быть доступны инструменты в `PATH`, Docker Engine, правильный Kubernetes
context и права на обновление Deployment. Если Jenkins работает как служба,
проверьте доступы именно учетной записи службы. Не храните учетные данные в
`Jenkinsfile`.

## Локальная проверка

```powershell
dotnet restore TouristTrips.sln
dotnet build TouristTrips.sln --configuration Release --no-restore
dotnet test Tests_\Tests_.csproj --configuration Release --no-build
dotnet publish 1\Server.csproj --configuration Release --no-restore --output 1\publish
docker build --tag riot-server:local .
```

Локально после развертывания нагрузочную проверку запускает та же команда,
что и Jenkins:

```powershell
.\scripts\Verify-Deployment.ps1
```

Для ручной проверки предметной операции откройте port-forward:

```powershell
kubectl port-forward service/riot-server 5000:5000
```

В другом терминале запустите клиент, выберите регистрацию туриста на тур,
затем отмену созданного бронирования:

```powershell
$env:SERVER_HOST = "127.0.0.1"
$env:SERVER_PORT = "5000"
dotnet run --project Client
```

Текущая конфигурация кластера (`k8s/deployment.yaml`) использует namespace
`default`, Deployment `riot-server` и контейнер `server`.
