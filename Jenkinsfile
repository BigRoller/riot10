pipeline {
    agent any

    options {
        skipDefaultCheckout(true)
        timestamps()
    }

    parameters {
        choice(
            name: 'KUBERNETES_PROVIDER',
            choices: ['docker-desktop', 'minikube'],
            description: 'Источник локального Docker-образа для Kubernetes'
        )
    }

    stages {
        stage('Checkout') {
            steps {
                checkout scm
            }
        }

        stage('Restore') {
            steps {
                bat 'dotnet restore TouristTrips.sln'
            }
        }

        stage('Build') {
            steps {
                bat 'dotnet build TouristTrips.sln --configuration Release --no-restore'
            }
        }

        stage('Test') {
            steps {
                bat 'dotnet test Tests_/Tests_.csproj --configuration Release --no-build --logger "trx;LogFileName=tests.trx" --results-directory TestResults'
            }
        }

        stage('Package') {
            steps {
                bat 'dotnet publish 1/Server.csproj --configuration Release --no-restore --output 1/publish'
                bat 'docker build --tag riot-server:%BUILD_NUMBER% .'
            }
        }

        stage('Deploy') {
            steps {
                script {
                    if (params.KUBERNETES_PROVIDER == 'minikube') {
                        bat 'minikube image load riot-server:%BUILD_NUMBER%'
                    }
                }
                bat 'kubectl set image deployment/riot-server server=riot-server:%BUILD_NUMBER%'
                bat 'kubectl rollout status deployment/riot-server --timeout=300s'
                bat 'kubectl get deployment riot-server -o wide'
                bat 'kubectl get pods'
            }
        }

        stage('Verify') {
            steps {
                bat 'powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Verify-Deployment.ps1'
            }
        }
    }

    post {
        always {
            archiveArtifacts artifacts: 'TestResults/**/*.trx', allowEmptyArchive: true
        }
    }
}
