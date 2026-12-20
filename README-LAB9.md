# Лабораторная работа № 9

Проект: туристические поездки (вариант № 15).

## Развертывание

Для Docker Desktop или Minikube:

```powershell
.\scripts\Deploy-Lab9.ps1
```

Для Minikube:

```powershell
.\scripts\Deploy-Lab9.ps1 -Environment minikube
```

Проверка кластера и ресурсов:

```powershell
kubectl config current-context
kubectl cluster-info
kubectl get nodes
kubectl get deployments
kubectl get pods
kubectl get services
kubectl get events --sort-by=.metadata.creationTimestamp
```

## Доступ к приложению

```powershell
kubectl port-forward service/riot-server 5000:5000
```

В другом терминале запустите клиента:

```powershell
$env:SERVER_HOST="127.0.0.1"
$env:SERVER_PORT="5000"
dotnet run --project Client
```

## Масштабирование и восстановление

```powershell
kubectl scale deployment riot-server --replicas=3
kubectl get pods
kubectl scale deployment riot-server --replicas=2
kubectl get pods
kubectl scale deployment riot-server --replicas=3
kubectl delete pod <имя-pod>
kubectl get pods
kubectl get deployments
```

## Конфигурация

ConfigMap передает переменную `APP_MODE=kubernetes`. Deployment ссылается на ключ `APP_MODE`.
После изменения ConfigMap запущенные Pod пересоздаются только при обновлении Deployment:

```powershell
kubectl apply -f k8s\configmap.yaml
kubectl rollout restart deployment/riot-server
kubectl rollout status deployment/riot-server
kubectl get pods
kubectl logs <имя-pod>
```

## Unit-тесты

```powershell
dotnet test TouristTrips.sln
```
