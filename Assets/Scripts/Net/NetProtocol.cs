using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace IntoTheAbyss.Net
{
    /// <summary>
    /// Every message type on the wire. A message is framed as [int32 length][byte type][payload].
    /// Lobby messages are handled by <see cref="NetSession"/>, game messages by <see cref="NetGame"/>.
    /// </summary>
    public enum Msg : byte
    {
        // ---- lobby / session
        Hello = 1,        // client -> host: name, colour, version
        Welcome,          // host -> client: your id, phase, goal
        Reject,           // host -> client: why you cannot join
        Players,          // host -> all: the player list
        Profile,          // client -> host: new name / colour / ready
        LoadGame,         // host -> all: load the game scene (start or restart)
        Ready,            // client -> host: the game scene is loaded, send me the world
        Ping,
        Pong,
        Bye,              // either side: leaving on purpose
        Settings,         // host -> all: lobby options (contract length)

        // ---- divers
        PlayerState = 20, // client -> host -> others: where my diver is and what it is doing
        Shot,             // client -> host -> others: I fired (visual only on the others)
        Died,             // client -> host: I was killed by ...
        HurtPlayer,       // host -> client: a monster bit you
        Feed,             // host -> all: a line for the event feed
        SubSay,           // host -> all: a submarine warning line

        // ---- submarine
        SubInput = 30,    // pilot client -> host: helm input
        SubState,         // host -> all: position, heading, speed, docked
        SubDamage,        // host -> all: which damage points are broken, flooding
        Repair,           // client -> host: I repaired damage point n
        SubImpact,        // client -> host: my explosion hit the hull
        Openable,         // any -> host -> others: a door / hatch / gate opened or closed
        DockFlood,        // any -> host -> others: the dock is flooding

        // ---- monsters (the host runs them, everyone else shows puppets)
        MonSpawn = 40,
        MonStates,
        MonHit,           // client -> host: I hit monster n
        MonGone,
        Summon,           // client -> host: test key N

        // ---- the match
        Score = 50,       // host -> all: team bounty, kills, per-player stats
        GameOver,         // host -> all: win / lose, reason, time
    }

    /// <summary>Builds one message. Use <see cref="Framed"/> to get the bytes to send.</summary>
    public sealed class NetWriter
    {
        readonly MemoryStream ms = new MemoryStream(64);
        readonly BinaryWriter w;

        public NetWriter(Msg type)
        {
            w = new BinaryWriter(ms, Encoding.UTF8);
            w.Write(0);                 // length placeholder
            w.Write((byte)type);
        }

        public NetWriter Put(byte v) { w.Write(v); return this; }
        public NetWriter Put(sbyte v) { w.Write(v); return this; }
        public NetWriter Put(bool v) { w.Write(v); return this; }
        public NetWriter Put(short v) { w.Write(v); return this; }
        public NetWriter Put(ushort v) { w.Write(v); return this; }
        public NetWriter Put(int v) { w.Write(v); return this; }
        public NetWriter Put(float v) { w.Write(v); return this; }
        public NetWriter Put(string v) { w.Write(v ?? ""); return this; }
        public NetWriter Put(Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); return this; }
        public NetWriter Put(Quaternion q) { w.Write(q.x); w.Write(q.y); w.Write(q.z); w.Write(q.w); return this; }

        /// <summary>The finished message with its length prefix.</summary>
        public byte[] Framed()
        {
            w.Flush();
            var bytes = ms.ToArray();
            int len = bytes.Length - 4;
            bytes[0] = (byte)len; bytes[1] = (byte)(len >> 8); bytes[2] = (byte)(len >> 16); bytes[3] = (byte)(len >> 24);
            return bytes;
        }
    }

    /// <summary>Reads one received message (the type byte is already consumed).</summary>
    public sealed class NetReader
    {
        readonly BinaryReader r;
        public readonly Msg Type;

        public NetReader(byte[] payload)
        {
            r = new BinaryReader(new MemoryStream(payload), Encoding.UTF8);
            Type = (Msg)r.ReadByte();
        }

        public byte Byte() => r.ReadByte();
        public sbyte SByte() => r.ReadSByte();
        public bool Bool() => r.ReadBoolean();
        public short Short() => r.ReadInt16();
        public ushort UShort() => r.ReadUInt16();
        public int Int() => r.ReadInt32();
        public float Float() => r.ReadSingle();
        public string Str() => r.ReadString();
        public Vector3 Vec() => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        public Quaternion Rot()
        {
            var q = new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            float m = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            return m > 1e-4f ? new Quaternion(q.x / m, q.y / m, q.z / m, q.w / m) : Quaternion.identity;
        }
        public bool More => r.BaseStream.Position < r.BaseStream.Length;
    }

    /// <summary>
    /// Snapshot interpolation for something another machine moves: keep the last few states and show the one
    /// from <see cref="Delay"/> seconds ago, blended, so 15-20 updates a second look smooth.
    /// </summary>
    public sealed class NetInterp
    {
        public const float Delay = 0.12f;
        struct Snap { public float t; public Vector3 p; public Quaternion r; }
        readonly Snap[] buf = new Snap[8];
        int count;

        public bool HasData => count > 0;

        public void Push(Vector3 p, Quaternion r)
        {
            float now = Time.unscaledTime;
            if (count == buf.Length) { Array.Copy(buf, 1, buf, 0, buf.Length - 1); count--; }
            buf[count++] = new Snap { t = now, p = p, r = r };
        }

        public void Clear() => count = 0;

        public Vector3 LatestPos => count > 0 ? buf[count - 1].p : Vector3.zero;

        public bool Sample(out Vector3 p, out Quaternion r)
        {
            p = Vector3.zero; r = Quaternion.identity;
            if (count == 0) return false;
            float t = Time.unscaledTime - Delay;
            if (t <= buf[0].t || count == 1) { p = buf[0].p; r = buf[0].r; if (count == 1) { p = buf[0].p; r = buf[0].r; } return true; }
            for (int i = count - 1; i > 0; i--)
            {
                if (buf[i - 1].t <= t)
                {
                    var a = buf[i - 1]; var b = buf[i];
                    if (t >= b.t)
                    {
                        // past the newest state: hold it (a short extrapolation would overshoot on stops)
                        p = b.p; r = b.r; return true;
                    }
                    float k = (t - a.t) / Mathf.Max(1e-4f, b.t - a.t);
                    p = Vector3.LerpUnclamped(a.p, b.p, k);
                    r = Quaternion.Slerp(a.r, b.r, k);
                    return true;
                }
            }
            p = buf[count - 1].p; r = buf[count - 1].r;
            return true;
        }
    }
}
