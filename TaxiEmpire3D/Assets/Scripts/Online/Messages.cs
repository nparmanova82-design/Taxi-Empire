using System;
using TaxiEmpire.SaveSystem;

namespace TaxiEmpire.Online
{
    // Shapes of the JSON exchanged with the game server (see server/app.py); JsonUtility needs plain fields.

    [Serializable]
    public sealed class ServerMessage
    {
        public string t;
        public int pid, room;
        public string id, by, why, name, car, d;
        public bool end;
        public int fare, tip, xp, trip, orders;
        public long earned;
        public DriverInfo[] drivers;
        public CarSnapshot[] cars;
        public OfferInfo[] offers;
        public TopRow[] top;
    }

    [Serializable]
    public sealed class DriverInfo
    {
        public int pid;
        public string name, car;
    }

    [Serializable]
    public sealed class CarSnapshot
    {
        public int pid;
        public string car;
        public float x, y, z, r, v;
        public int l;
    }

    [Serializable]
    public sealed class OfferInfo
    {
        public string id, cls;
        public float[] from, to;
        public int trip, fare, left;
    }

    [Serializable]
    public sealed class TopRow
    {
        public string name;
        public long earned;
        public int orders;
    }

    [Serializable]
    internal sealed class AuthMessage
    {
        public string t = "auth", token, car;
        public int level;
    }

    [Serializable]
    internal sealed class StateMessage
    {
        public string t = "state", car;
        public float[] p = new float[3];
        public float r, v;
        public int l;
        public bool reset;
    }

    [Serializable]
    internal sealed class VoiceMessage
    {
        public string t = "voice", d;
        public bool end;
        public int n;
    }

    [Serializable]
    internal sealed class OrderMessage
    {
        public string t, id;
        public float stars;
    }

    [Serializable]
    internal sealed class Credentials
    {
        public string name, password;
    }

    [Serializable]
    internal sealed class LoginReply
    {
        public string token, name, error;
    }

    [Serializable]
    internal sealed class MeReply
    {
        public string name;
        public bool has_career;
        public SaveData career;
        public long earned;
        public int orders;
    }

    [Serializable]
    internal sealed class CareerUpload
    {
        public SaveData data;
    }
}
