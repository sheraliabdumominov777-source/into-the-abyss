using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

// Unconfigured instances are exclusively for local testing.
var certPath = Environment.GetEnvironmentVariable("ABYSS_PFX");
using var certificate = string.IsNullOrWhiteSpace(certPath) ? null :
    X509CertificateLoader.LoadPkcs12FromFile(certPath, Environment.GetEnvironmentVariable("ABYSS_PFX_PASSWORD"));
if (certificate != null && !certificate.HasPrivateKey) throw new InvalidOperationException("A server private key is required.");
// ABYSS_PLAIN=1 opens a server with no certificate to the internet. Players then enter its IP address.
var plain = Environment.GetEnvironmentVariable("ABYSS_PLAIN") == "1";
var bind = certificate == null && !plain ? IPAddress.Loopback : IPAddress.Any;
var listener = new TcpListener(bind, int.Parse(Environment.GetEnvironmentVariable("ABYSS_PORT") ?? "7780"));
var rooms = new ConcurrentDictionary<string,Room>();
var waiting = new ConcurrentDictionary<string,Ticket>();
var slots = new SemaphoreSlim(128);
listener.Start();
Console.WriteLine($"Into The Abyss relay listening on {listener.LocalEndpoint} ({(certificate != null ? "TLS" : plain ? "plain, no encryption: players enter the IP address" : "local test")})");
while (true)
{
    var socket = await listener.AcceptTcpClientAsync();
    if (!slots.Wait(0)) { socket.Dispose(); continue; }
    _ = Handle(socket);
}

async Task Handle(TcpClient socket)
{
    try
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var ct = timeout.Token;
        socket.NoDelay = true;
        using Stream stream = certificate == null ? socket.GetStream() : new SslStream(socket.GetStream());
        if (stream is SslStream tls)
            await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate=certificate },ct);
        var request = (await Line(stream,ct)).Split(' ');
        if (request is ["HOST"])
        {
            var hosted = new Room(stream);
            string code;
            do code = Convert.ToHexString(RandomNumberGenerator.GetBytes(5)); while (!rooms.TryAdd(code,hosted));
            try
            {
                await hosted.Send("ROOM "+code,ct);
                while (true)
                {
                    using var tick = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                    if (await Line(stream,tick.Token)!="PING") break;
                    await hosted.Send("PONG",tick.Token);
                }
            }
            finally { rooms.TryRemove(code,out _); hosted.End.Cancel(); }
        }
        else if (request is ["JOIN",var id] && rooms.TryGetValue(id,out var room))
        {
            if (!room.Guests.Wait(0)) { await Send(stream,"Room full",ct); return; }
            string key=Convert.ToHexString(RandomNumberGenerator.GetBytes(20));
            var ticket = new Ticket();
            waiting[key]=ticket;
            try
            {
                await room.Send("LINK "+key,ct);
                var partner=await ticket.Channel.Task.WaitAsync(ct);
                await Send(stream,"OK",ct);
                await Send(partner,"OK",ct);
                using var pair = CancellationTokenSource.CreateLinkedTokenSource(room.End.Token);
                var a = Pump(stream,partner,pair.Token);
                var b = Pump(partner,stream,pair.Token);
                await Task.WhenAny(a,b);
                pair.Cancel();
                await Task.WhenAll(a,b);
            }
            finally { waiting.TryRemove(key,out _); ticket.Done.TrySetResult(); room.Guests.Release(); }
        }
        else if (request is ["LINK",var linkKey] && waiting.TryRemove(linkKey,out var linked))
        {
            linked.Channel.TrySetResult(stream);
            await linked.Done.Task;
        }
        else await Send(stream,"Room unavailable",ct);
    }
    catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException or System.Security.Authentication.AuthenticationException) {}
    catch (Exception ex) { Console.Error.WriteLine(ex.GetType().Name); }
    finally { socket.Dispose(); slots.Release(); }
}

static async Task Pump(Stream from,Stream to,CancellationToken end)
{
    var buffer=new byte[16384];
    using var idle=CancellationTokenSource.CreateLinkedTokenSource(end);
    while (true)
    {
        idle.CancelAfter(TimeSpan.FromSeconds(65));
        int n=await from.ReadAsync(buffer,idle.Token);
        if (n==0) return;
        await to.WriteAsync(buffer.AsMemory(0,n),idle.Token);
    }
}
static async Task<string> Line(Stream s,CancellationToken token)
{
    var data=new byte[96];
    for(int i=0;i<data.Length;i++)
    {
        await s.ReadExactlyAsync(data.AsMemory(i,1),token);
        if(data[i]==10) return Encoding.ASCII.GetString(data,0,i);
    }
    throw new IOException();
}
static Task Send(Stream s,string line,CancellationToken token) =>
    s.WriteAsync(Encoding.ASCII.GetBytes(line+"\n"),token).AsTask();

sealed class Ticket
{
    public readonly TaskCompletionSource<Stream> Channel = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public readonly TaskCompletionSource Done = new(TaskCreationOptions.RunContinuationsAsynchronously);
}
sealed class Room(Stream stream)
{
    public readonly SemaphoreSlim Guests = new(3);
    public readonly CancellationTokenSource End = new();
    readonly SemaphoreSlim writer = new(1);
    public async Task Send(string message, CancellationToken token)
    {
        await writer.WaitAsync(token);
        try { await stream.WriteAsync(Encoding.ASCII.GetBytes(message+"\n"),token); }
        finally { writer.Release(); }
    }
}

