using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using TouristTrips.Shared;

namespace TouristTrips.Server;

public class TcpServer
{
  private readonly int _port;
  private readonly RequestHandler _requestHandler;

  private static int _clientCounter = 0;

  public TcpServer(
      int port,
      RequestHandler requestHandler)
  {
    _port = port;
    _requestHandler = requestHandler;
  }

  public async Task StartAsync()
  {
    TcpListener listener = new(
        IPAddress.Any,
        _port
    );

    listener.Start();

    Console.WriteLine(
        $"[{DateTime.Now:HH:mm:ss.fff}] " +
        $"Server started on port {_port}"
    );

    Console.WriteLine(
        $"[{DateTime.Now:HH:mm:ss.fff}] " +
        "Waiting for clients..."
    );

    while (true)
    {
      try
      {
        TcpClient client =
            await listener.AcceptTcpClientAsync();

        int clientId =
            Interlocked.Increment(
                ref _clientCounter
            );

        Console.WriteLine(
            $"[{DateTime.Now:HH:mm:ss.fff}] " +
            $"Client {clientId} connected. " +
            $"Endpoint={client.Client.RemoteEndPoint}"
        );

        _ = HandleClientAsync(
            client,
            clientId
        );
      }
      catch (Exception ex)
      {
        Console.WriteLine(
            $"[{DateTime.Now:HH:mm:ss.fff}] " +
            $"Server error: {ex.Message}"
        );
      }
    }
  }

  private async Task HandleClientAsync(
      TcpClient client,
      int clientId)
  {
    using (client)
    {
      try
      {
        NetworkStream stream =
            client.GetStream();

        Console.WriteLine(
            $"[{DateTime.Now:HH:mm:ss.fff}] " +
            $"Client {clientId}: " +
            $"processing started. " +
            $"Task={Task.CurrentId?.ToString() ?? "null"}, " +
            $"Thread={Environment.CurrentManagedThreadId}"
        );

        while (client.Connected)
        {
          string? json =
              await ReceiveMessageAsync(stream);

          if (json == null)
          {
            break;
          }

          string operation =
              GetOperation(json);

          Console.WriteLine(
              $"[{DateTime.Now:HH:mm:ss.fff}] " +
              $"Client {clientId}: START " +
              $"Operation={operation}, " +
              $"Task={Task.CurrentId?.ToString() ?? "null"}, " +
              $"Thread={Environment.CurrentManagedThreadId}"
          );

          DateTime startTime =
              DateTime.Now;

          Response response =
              await _requestHandler.HandleAsync(json);

          TimeSpan elapsed =
              DateTime.Now - startTime;

          string responseJson =
              JsonSerializer.Serialize(response);

          await SendMessageAsync(
              stream,
              responseJson
          );

          Console.WriteLine(
              $"[{DateTime.Now:HH:mm:ss.fff}] " +
              $"Client {clientId}: END " +
              $"Operation={operation}, " +
              $"Success={response.Success}, " +
              $"Elapsed={elapsed.TotalSeconds:F3}s, " +
              $"Task={Task.CurrentId?.ToString() ?? "null"}, " +
              $"Thread={Environment.CurrentManagedThreadId}"
          );
        }
      }
      catch (IOException)
      {
        Console.WriteLine(
            $"[{DateTime.Now:HH:mm:ss.fff}] " +
            $"Client {clientId}: " +
            "Ошибка сетевого взаимодействия."
        );
      }
      catch (SocketException ex)
      {
        Console.WriteLine(
            $"[{DateTime.Now:HH:mm:ss.fff}] " +
            $"Client {clientId}: " +
            $"Socket error: {ex.Message}"
        );
      }
      catch (Exception ex)
      {
        Console.WriteLine(
            $"[{DateTime.Now:HH:mm:ss.fff}] " +
            $"Client {clientId}: " +
            $"Client error: {ex.Message}"
        );
      }
    }

    Console.WriteLine(
        $"[{DateTime.Now:HH:mm:ss.fff}] " +
        $"Client {clientId} disconnected."
    );
  }

  private static string GetOperation(string json)
  {
    try
    {
      using JsonDocument document =
          JsonDocument.Parse(json);

      if (document.RootElement.TryGetProperty(
              "Operation",
              out JsonElement operation))
      {
        return operation.GetString() ?? "Unknown";
      }

      if (document.RootElement.TryGetProperty(
              "operation",
              out operation))
      {
        return operation.GetString() ?? "Unknown";
      }

      return "Unknown";
    }
    catch
    {
      return "InvalidJson";
    }
  }

  private static async Task SendMessageAsync(
      NetworkStream stream,
      string message)
  {
    byte[] data =
        Encoding.UTF8.GetBytes(message);

    byte[] length =
        BitConverter.GetBytes(data.Length);

    await stream.WriteAsync(length);

    await stream.WriteAsync(data);

    await stream.FlushAsync();
  }

  private static async Task<string?> ReceiveMessageAsync(
      NetworkStream stream)
  {
    byte[] lengthBuffer =
        new byte[4];

    bool received =
        await ReadExactlyAsync(
            stream,
            lengthBuffer
        );

    if (!received)
    {
      return null;
    }

    int length =
        BitConverter.ToInt32(
            lengthBuffer,
            0
        );

    if (length <= 0 ||
        length > 1_000_000)
    {
      throw new InvalidDataException(
          "Некорректный размер сообщения."
      );
    }

    byte[] data =
        new byte[length];

    received =
        await ReadExactlyAsync(
            stream,
            data
        );

    if (!received)
    {
      return null;
    }

    return Encoding.UTF8.GetString(data);
  }

  private static async Task<bool> ReadExactlyAsync(
      NetworkStream stream,
      byte[] buffer)
  {
    int offset = 0;

    while (offset < buffer.Length)
    {
      int count =
          await stream.ReadAsync(
              buffer.AsMemory(
                  offset,
                  buffer.Length - offset
              )
          );

      if (count == 0)
      {
        return false;
      }

      offset += count;
    }

    return true;
  }
}