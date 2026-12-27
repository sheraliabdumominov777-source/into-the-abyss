using System.Collections.Generic;
using UnityEngine;

namespace IntoTheAbyss.Monsters
{
    /// <summary>How a species behaves (the state machine in <see cref="Monster"/> branches on this).</summary>
    public enum Behaviour
    {
        Schooler,   // small fish in loose groups; bites only when cornered or shot
        Hunter,     // chases what it senses, bites, swims off, comes back
        Ambusher,   // hangs still behind its lure, lunges when prey comes close
        Drifter,    // slow; stings or grabs whatever drifts into it
        Walker,     // crawls the seabed
        Lurker,     // waits in the floor and strikes upwards
    }

    /// <summary>The stats of one kind of monster. Zone 2 copies of the first sheet get <see cref="Zone2"/> on top.</summary>
    public class SpeciesInfo
    {
        public string id, display;
        public int sheet;                 // 1 = zones 1-2, 2 = zone 3 giants
        public Behaviour behaviour;
        public float health;
        public float cruise, chase;       // m/s
        public float turn;                // degrees per second
        public float sense;               // metres
        public float bite;                // damage to a diver
        public int subBite;               // 0 = leaves the boat alone, 1 bites (one leak), 2 rams (two), 3 smashes (CreatureHit)
        public float reach;               // metres from the mouth
        public float attackCooldown = 2.5f;
        public float armour = 1f;         // damage multiplier against piercing and pulse hits
        public bool flees;                // runs when badly hurt
        public float bounty;              // what a kill is worth (for the hunt log; trading comes later)

        public const float Zone2Scale = 1.4f, Zone2Speed = 1.35f, Zone2Health = 1.6f, Zone2Damage = 1.3f;

        public static readonly Dictionary<string, SpeciesInfo> All = new Dictionary<string, SpeciesInfo>();

        static SpeciesInfo Add(string id, string display, int sheet, Behaviour b, float hp, float cruise, float chase, float turn,
                               float sense, float bite, int subBite, float reach, float cooldown = 2.5f, float armour = 1f, bool flees = false, float bounty = 10f)
        {
            var s = new SpeciesInfo { id = id, display = display, sheet = sheet, behaviour = b, health = hp, cruise = cruise, chase = chase, turn = turn,
                                      sense = sense, bite = bite, subBite = subBite, reach = reach, attackCooldown = cooldown, armour = armour, flees = flees, bounty = bounty };
            All[id] = s;
            return s;
        }

        static SpeciesInfo()
        {
            //   id               name               sheet behaviour          hp    cruise chase turn  sense bite sub reach cd    armour flees  bounty
            Add("Slatefin",      "Slatefin",          1, Behaviour.Schooler,  35,   1.6f, 4.2f, 160f, 14f,  6f,  0, 0.9f, 1.6f, 1f,   true,  8f);
            Add("Rustjaw",       "Rustjaw",           1, Behaviour.Hunter,    60,   1.8f, 4.8f, 150f, 22f,  10f, 0, 1.1f, 2.0f, 1f,   true,  15f);
            Add("GlowEel",       "Glow Eel",          1, Behaviour.Hunter,    80,   1.4f, 4.4f, 120f, 18f,  12f, 0, 1.0f, 2.4f, 1f,   false, 20f);
            Add("LanternJelly",  "Lantern Jelly",     1, Behaviour.Drifter,   30,   0.5f, 0.9f, 40f,  6f,   9f,  0, 1.3f, 1.5f, 1f,   false, 12f);
            Add("LampSquid",     "Lamp Squid",        1, Behaviour.Hunter,    70,   2.0f, 5.5f, 140f, 24f,  11f, 0, 1.6f, 2.2f, 1f,   true,  22f);
            Add("LureAngler",    "Lure Angler",       1, Behaviour.Ambusher,  75,   0.6f, 5.0f, 150f, 16f,  16f, 1, 1.0f, 2.6f, 1f,   false, 25f);
            Add("Shellcrab",     "Shellcrab",         1, Behaviour.Walker,    90,   1.2f, 2.6f, 110f, 12f,  12f, 1, 1.4f, 2.2f, 0.6f, false, 25f);
            Add("Gillshark",     "Gillshark",         1, Behaviour.Hunter,    220,  2.6f, 6.2f, 95f,  34f,  22f, 2, 2.0f, 3.0f, 1f,   false, 60f);
            Add("Gulper",        "Gulper",            1, Behaviour.Hunter,    380,  2.2f, 5.0f, 70f,  38f,  30f, 2, 3.2f, 4.0f, 0.9f, false, 90f);

            Add("Rimejaw", "Rimejaw", 2, Behaviour.Hunter, 3000, 3.5f, 9f, 25f, 118f, 55f, 3, 8f, 7f, .76f, false, 900f);
            Add("Veilreaper", "Veilreaper", 2, Behaviour.Drifter, 1800, 1.8f, 5f, 39f, 105f, 40f, 3, 10f, 5.5f, .92f, false, 750f);
            Add("BoneWhale",     "Bone Whale",        2, Behaviour.Hunter,    2200, 3.2f, 7.5f, 32f,  80f,  45f, 3, 9.0f, 6.0f, 0.8f, false, 600f);
            Add("HollowWarden",  "Hollow Warden",     2, Behaviour.Drifter,   1000, 1.4f, 3.6f, 50f,  60f,  35f, 3, 4.0f, 4.5f, 1f,   false, 450f);
            Add("AbyssIsopod",   "Abyss Isopod",      2, Behaviour.Walker,    1600, 1.8f, 4.0f, 45f,  45f,  38f, 3, 5.5f, 4.0f, 0.5f, false, 500f);
            Add("ThornLamprey",  "Thorn Lamprey",     2, Behaviour.Hunter,    1300, 3.0f, 8.0f, 55f,  75f,  40f, 3, 3.5f, 5.0f, 0.9f, false, 550f);
            Add("DeepKraken",    "Deep Kraken",       2, Behaviour.Hunter,    1900, 1.8f, 5.0f, 45f,  65f,  42f, 3, 9.0f, 5.0f, 0.9f, false, 650f);
            Add("GraveAngler",   "Grave Angler",      2, Behaviour.Ambusher,  1200, 0.8f, 7.0f, 60f,  40f,  48f, 3, 4.5f, 5.0f, 0.9f, false, 500f);
            Add("RibSerpent",    "Rib Serpent",       2, Behaviour.Hunter,    1500, 3.4f, 8.5f, 60f,  80f,  42f, 3, 4.0f, 5.0f, 0.9f, false, 600f);
            Add("AbyssMaw",      "Abyss Maw",         2, Behaviour.Lurker,    2600, 0f,   0f,   0f,   34f,  60f, 3, 9.0f, 5.0f, 0.7f, false, 800f);
        }

        public static SpeciesInfo Get(string id) => All.TryGetValue(id, out var s) ? s : null;
    }
}
