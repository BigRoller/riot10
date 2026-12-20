param(
  [ValidateSet("docker-desktop", "minikube")]
  [string]$Environment = "docker-desktop"
)

$ErrorActionPreference = "Stop"
Set-Location (Split-Path -Parent $PSScriptRoot)

kubectl config current-context
kubectl cluster-info
dotnet publish 1\Server.csproj -c Release -o 1\publish --no-restore
docker build -t riot-server:1.0 .

if ($Environment -eq "minikube") {
  minikube image load riot-server:1.0
}

kubectl apply -f k8s\secret.yaml
kubectl apply -f k8s\configmap.yaml
kubectl apply -f k8s\primary-db.yaml
kubectl apply -f k8s\replica-db.yaml

kubectl rollout status deployment/primary-db --timeout=10m
kubectl rollout status deployment/replica-db --timeout=10m

kubectl apply -f k8s\deployment.yaml
kubectl apply -f k8s\service.yaml

kubectl rollout status deployment/riot-server --timeout=5m
kubectl get nodes
kubectl get deployments
kubectl get pods
kubectl get services
