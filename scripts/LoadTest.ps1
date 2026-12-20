param(
    [string]$HostName = "127.0.0.1",
    [int]$Port = 5000,
    [int]$Requests = 100
)

$success = 0
$failure = 0
$elapsed = [System.Diagnostics.Stopwatch]::StartNew()

function Read-Exactly {
    param(
        [System.IO.Stream]$Stream,
        [int]$Length
    )

    $buffer = New-Object byte[] $Length
    $offset = 0
    while ($offset -lt $Length) {
        $read = $Stream.Read($buffer, $offset, $Length - $offset)
        if ($read -eq 0) {
            throw "Connection closed before the full response was received."
        }
        $offset += $read
    }

    return ,$buffer
}

foreach ($requestNumber in 1..$Requests) {
    $client = $null
    try {
        $client = [System.Net.Sockets.TcpClient]::new()
        $client.Connect($HostName, $Port)
        $stream = $client.GetStream()

        $request = '{"Operation":"GetServerTime"}'
        $bytes = [Text.Encoding]::UTF8.GetBytes($request)
        $stream.Write([BitConverter]::GetBytes($bytes.Length), 0, 4)
        $stream.Write($bytes, 0, $bytes.Length)

        $lengthBytes = Read-Exactly -Stream $stream -Length 4
        $length = [BitConverter]::ToInt32($lengthBytes, 0)
        if ($length -le 0) {
            throw "Server returned an invalid response length: $length"
        }

        $responseBytes = Read-Exactly -Stream $stream -Length $length
        $response = [Text.Encoding]::UTF8.GetString($responseBytes) | ConvertFrom-Json
        if (-not $response.Success) {
            throw "Server returned an unsuccessful response."
        }

        $success++
    }
    catch {
        $failure++
        Write-Warning "Request $requestNumber failed: $($_.Exception.Message)"
    }
    finally {
        if ($null -ne $client) {
            $client.Dispose()
        }
    }
}

$elapsed.Stop()
Write-Host ("Requests={0} Success={1} Failure={2} Elapsed={3:F3}s" -f `
    $Requests, $success, $failure, $elapsed.Elapsed.TotalSeconds)

if ($failure -gt 0) {
    throw "$failure of $Requests requests failed."
}
