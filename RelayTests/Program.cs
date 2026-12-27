using IntoTheAbyss.Net;
using System.Collections.Concurrent;
using System.Net;

const string address = "127.0.0.1:17780";
static void Check(bool condition,string name)
{
    if(!condition) throw new Exception(name);
    Console.WriteLine("PASS "+name);
}
static NetEvent Next(ConcurrentQueue<NetEvent> queue,NetEvent.Kind kind)
{
    if(!SpinWait.SpinUntil(()=>!queue.IsEmpty,6000) || !queue.TryDequeue(out var e) || e.kind!=kind)
        throw new Exception("Expected "+kind);
    return e;
}
static void Exchange(ConcurrentQueue<NetEvent> host,ConcurrentQueue<NetEvent> client, List<NetConnection> peers)
{
    var a=Next(host, NetEvent.Kind.Connected).conn;
    var b=Next(client, NetEvent.Kind.Connected).conn;
    peers.Add(a);peers.Add(b);
    var data=new byte[65004];
    new Random(314).NextBytes(data);
    BitConverter.GetBytes(65000).CopyTo(data,0);
    a.Send(data);
    b.Send(data);
    Check(Next(client,NetEvent.Kind.Data).data.SequenceEqual(data.Skip(4)) &&
          Next(host,NetEvent.Kind.Data).data.SequenceEqual(data.Skip(4)),"both directions, 65 KB");
}
static void Refuse(string code,string reason)
{
    using var rejected=new RoomRelay(address,new());
    rejected.Start(code);
    Check(SpinWait.SpinUntil(()=>rejected.Error!=null,5000) && rejected.Error.Contains(reason),reason);
}
var host=new ConcurrentQueue<NetEvent>();
var peers=new List<NetConnection>();
using var room=new RoomRelay(address,host);
room.Start(null);
Check(SpinWait.SpinUntil(()=>room.Room!=null,6000),"create room");
Refuse("0000000000","Check the room code");
for(int i=0;i<3;i++)
{
    var client=new ConcurrentQueue<NetEvent>();
    using var guest=new RoomRelay(address,client);
    guest.Start(room.Room);
    Exchange(host,client,peers);
}
Refuse(room.Room,"Room full");
Thread.Sleep(6200);
Check(room.Error==null && peers.All(p=>!p.Closed),"control heartbeat and 4 divers");
room.Dispose();
Check(SpinWait.SpinUntil(()=>peers.All(p=>p.Closed),6000),"host exit disconnects everyone");
Refuse(room.Room,"Check the room code");
var local=new ConcurrentQueue<NetEvent>();
var lan=new NetListener(IPAddress.Loopback,17779,local);
try
{
    var client=new ConcurrentQueue<NetEvent>();
    NetConnector.Connect("127.0.0.1",17779,4000,client);
    Exchange(local,client,peers);
    Console.WriteLine("PASS direct LAN transport");
}
finally { lan.Stop();foreach(var p in peers)p.Close(null); }
