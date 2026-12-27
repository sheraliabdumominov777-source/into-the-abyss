using UnityEngine;

namespace IntoTheAbyss
{
    /// <summary>Shared layout for the dive instruments and context prompts.</summary>
    internal static class DiveHud
    {
        public static readonly Color Ice = new Color(.37f,.94f,1f);
        public static readonly Color Gold = new Color(1,.79f,.38f);
        public static readonly Color Danger = new Color(1,.38f,.31f);
        static readonly Color Glass = new Color(.014f,.056f,.09f,.82f);
        static readonly Color Track = new Color(.17f,.29f,.35f);
        static readonly Color Pale = new Color(.84f,.95f,1f);
        static bool Narrow => Screen.width < 660;
        static float Edge => Narrow ? 6 : 16;
        static float Width => Mathf.Min(272, (Screen.width - Edge * 4) / (Narrow ? 2 : 3));
        public static float FeedY => Narrow ? 90 : 74;
        static GUIStyle label;

        static void Fill(Rect r, Color c)
        {
            Color old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        static void Text(Rect r, string text, Color c, int size, TextAnchor align = TextAnchor.MiddleLeft)
        {
            if (label == null) label = new GUIStyle(GUI.skin.label) {
                fontStyle = FontStyle.Bold, padding = new RectOffset(), wordWrap = false, richText = false
            };
            label.alignment = align;
            label.normal.textColor = c;
            label.fontSize = size;
            var content = new GUIContent(text);
            while (label.fontSize > 9 && label.CalcSize(content).x > r.width) label.fontSize--;
            GUI.Label(r, content, label);
        }

        static void Panel(Rect r, Color c)
        {
            Fill(r, Glass);
            Fill(new Rect(r.x,r.y,3,r.height),c);
            Fill(new Rect(r.x+3,r.y,r.width-3,1),new Color(c.r,c.g,c.b,.26f));
        }

        static void Gauge(float x, float y, float width, string name, string value, float amount, Color c)
        {
            Panel(new Rect(x,y,width,42),c);
            Text(new Rect(x+10,y+2,width*.45f-10,26),name,c,12);
            Text(new Rect(x+width*.45f,y+2,width*.55f-9,26),value,Pale,16,TextAnchor.MiddleRight);
            float step = (width-19)/16;
            for (int i=0;i<16;i++)
            {
                var r = new Rect(x+10+i*step,y+30,step-1.5f,4);
                Fill(r,Track);
                r.width *= Mathf.Clamp01(amount*16-i);
                if (r.width>0) Fill(r,c);
            }
        }

        public static void Contract(float earned, float goal)
        {
            Gauge(Edge,Edge,Width,"BOUNTY",$"{earned:0} / {goal:0}",earned/Mathf.Max(1,goal),Gold);
        }

        public static void Hull(float hull, float flood, int faults)
        {
            float x = Narrow ? Screen.width-Edge-Width : (Screen.width-Width)/2;
            Color c = hull < .4f ? Danger : hull < .7f ? Gold : Ice;
            Gauge(x,Edge,Width,"HULL",$"{hull:0%}",hull,c);
            if (faults==0 && flood<=.01f) return;
            string s = faults==1 ? "1 REPAIR" : faults>1 ? $"{faults} REPAIRS" : "";
            if (flood>.01f) s += $"   WATER {flood:0%}";
            var r = new Rect(x,Edge+42,Width,19);
            Fill(r,Glass);
            Text(r,s,Danger,11,TextAnchor.MiddleCenter);
        }

        public static void Location(string place, float depth, int zone)
        {
            float x = Narrow ? Edge : Screen.width-Edge-Width;
            float y = Narrow ? Edge+44 : Edge;
            float h = Narrow ? 24 : 42;
            Color c = zone==3 ? Danger : zone==2 ? Gold : Ice;
            Panel(new Rect(x,y,Width,h),c);
            if (Width < 192) place = "ZONE " + zone;
            float split = Width < 192 ? Width*.53f : Width*.71f;
            Text(new Rect(x+9,y,split-10,h),place.ToUpperInvariant(),c,12);
            Text(new Rect(x+split,y,Width-split-7,h),$"{depth:0} m",Pale,16,TextAnchor.MiddleRight);
        }

        public static void Health(float hp, float max)
        {
            Gauge(Edge,Screen.height-166,Mathf.Min(190,Width),"VITALS",$"{Mathf.CeilToInt(hp)}",hp/max,hp/max<.3f ? Danger : Ice);
        }

        public static void Helm(string mode, float speed, float bearing, float engines)
        {
            float w=Mathf.Min(292,Screen.width-Edge*2);
            float x=Screen.width-Edge-w, y=Screen.height-Edge-60;
            Panel(new Rect(x,y,w,60),Ice);
            Text(new Rect(x+12,y+4,w-24,20),$"{mode}    /    ENGINE {engines:0%}",Ice,12);
            Text(new Rect(x+12,y+22,w-24,33),$"{speed:0.0} kn      HDG  {bearing:000}°",Pale,19);
        }

        public static void Prompt(string s, bool warning=false)
        {
            float w=Mathf.Min(Screen.width-20,Mathf.Clamp(s.Length*9+52,148,560));
            bool wrap = s.Length*8 > w-20;
            if (wrap)
            {
                int pos = s.LastIndexOf(' ',s.Length/2);
                if (pos > 0) s = s.Substring(0,pos) + "\n" + s.Substring(pos+1);
            }
            var r=new Rect((Screen.width-w)/2,warning ? Mathf.Max(100,Screen.height*.21f) : Screen.height*.72f,w,wrap ? 48 : 34);
            Panel(r,warning ? Gold : Ice);
            r.x+=9;
            r.width-=18;
            Text(r,s,warning ? Gold : Pale,15,TextAnchor.MiddleCenter);
        }

        public static void Guide(bool pilot, bool swim, bool seated, bool climb)
        {
            float w=Mathf.Min(Screen.width-16,302);
            float x=(Screen.width-w)/2, y=(Screen.height-180)/2;
            Panel(new Rect(x,y,w,180),Ice);
            void Row(int n, string key, string action)
            {
                Text(new Rect(x+14,y+10+n*27,102,25),key,Ice,13);
                Text(new Rect(x+119,y+10+n*27,w-130,25),action,Pale,14);
            }
            Row(0,"H", "Close controls");
            Row(1,climb ? "W / S" : "WASD",climb ? "Climb" : pilot ? "Steer" : swim ? "Swim" : "Move");
            Row(2,swim || pilot ? "Space / Ctrl" : "Space",swim || pilot ? "Rise / dive" : climb ? "Let go" : "Jump");
            Row(3,"E",seated ? "Leave seat" : "Use or pick up");
            Row(4,pilot ? "V" : "T",pilot ? "Switch camera" : "Helmet light");
            Row(5,pilot ? "Tab" : "Hold LMB",pilot ? "Crew scores" : "Repair with tool");
        }
    }
}
