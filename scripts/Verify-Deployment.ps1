param(
    [string]$ServiceName = "riot-server",
    [string]$HostName = "127.0.0.1",
    [int]$LocalPort = 15000,
    [int]$Requests = 100
)

$ErrorActionPreference = "Stop"
$serviceReady = $false
$serviceDeadline = [DateTime]::UtcNow.AddSeconds(120)

while ([DateTime]::UtcNow -lt $serviceDeadline) {
    $podOutput = & kubectl get pods -l "app=riot-server" -o json
    if ($LASTEXITCODE -ne 0) {
        throw "Failed to get application Pods from Kubernetes."
    }

    $pods = ($podOutput -join [Environment]::NewLine) | ConvertFrom-Json
    $terminatingPods = @($pods.items | Where-Object { $_.metadata.deletionTimestamp })
    $activePods = @($pods.items | Where-Object { -not $_.metadata.deletionTimestamp })
    $notReadyPods = @(
        $activePods | Where-Object {
            $_.status.phase -ne "Running" -or
            @($_.status.containerStatuses | Where-Object { -not $_.ready }).Count -gt 0
        }
    )

    $endpointOutput = & kubectl get endpoints $ServiceName -o json
    if ($LASTEXITCODE -ne 0) {
        throw "Failed to get endpoints for Service '$ServiceName'."
    }

    $endpointResource = ($endpointOutput -join [Environment]::NewLine) | ConvertFrom-Json
    $readyAddresses = @(
        $endpointResource.subsets |
            ForEach-Object { $_.addresses } |
            Where-Object { $null -ne $_ }
    )

    if ($activePods.Count -gt 0 -and
        $terminatingPods.Count -eq 0 -and
        $notReadyPods.Count -eq 0 -and
        $readyAddresses.Count -gt 0) {
        $serviceReady = $true
        break
    }

    Start-Sleep -Seconds 2
}

if (-not $serviceReady) {
    throw "Service '$ServiceName' did not have a ready endpoint after old Pods terminated."
}

$portForward = Start-Process `
    -FilePath "kubectl" `
    -ArgumentList @("port-forward", "service/$ServiceName", "$LocalPort`:5000") `
    -PassThru `
    -NoNewWindow

try {
    $deadline = [DateTime]::UtcNow.AddSeconds(30)
    $ready = $false
    $lastConnectionError = "The port-forward did not become ready."

    while ([DateTime]::UtcNow -lt $deadline) {
        if ($portForward.HasExited) {
            throw "kubectl port-forward exited with code $($portForward.ExitCode)."
        }

        $client = [System.Net.Sockets.TcpClient]::new()
        try {
            $client.Connect($HostName, $LocalPort)
            $ready = $true
            break
        }
        catch [System.Net.Sockets.SocketException] {
            $lastConnectionError = $_.Exception.Message
            Start-Sleep -Seconds 1
        }
        finally {
            $client.Dispose()
        }
    }

    if (-not $ready) {
        throw "Service port-forward was not ready: $lastConnectionError"
    }

    & "$PSScriptRoot\LoadTest.ps1" `
        -HostName $HostName `
        -Port $LocalPort `
        -Requests $Requests
}
finally {
    if (-not $portForward.HasExited) {
        Stop-Process -Id $portForward.Id
    }
}
