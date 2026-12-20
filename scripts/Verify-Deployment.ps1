param(
    [string]$ServiceName = "riot-server",
    [string]$HostName = "127.0.0.1",
    [int]$LocalPort = 15000,
    [int]$Requests = 100
)

$ErrorActionPreference = "Stop"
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
