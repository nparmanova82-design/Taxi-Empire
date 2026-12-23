using System;
using System.Collections.Generic;
using TaxiEmpire.Core;
using TaxiEmpire.Online;
using TaxiEmpire.Taxi;
using TaxiEmpire.UI;
using TaxiEmpire.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TaxiEmpire.Audio
{
    /// <summary>
    /// The taxi radio: the dispatcher announces events and new work, other drivers chat now and then, and in the shared city
    /// the players talk to each other — hold the button (or B), speak, let go, and everybody hears it through the static.
    /// </summary>
    public sealed class TaxiRadio : MonoBehaviour
    {
        [Serializable]
        public struct Line
        {
            public string key;
            public bool driver;
            public AudioClip ru, en;
        }

        private const float MaxTalk = 10f, ChunkSeconds = 0.25f;
        private static readonly Color On = Color.white, Off = new(1f, 1f, 1f, 0.3f);
        private static readonly Color Live = new(1f, 0.25f, 0.2f, 1f);

        public static TaxiRadio Instance { get; private set; }

        public Line[] lines = Array.Empty<Line>();
        public AudioSource source;
        public GameObject subtitleRoot;
        public Text subtitle;
        public Button toggleButton;
        public Image toggleIcon;
        public HoldButton talkButton;
        public Image talkIcon;
        private AudioClip squelch;

        private readonly Queue<(string text, AudioClip clip)> queue = new();
        private readonly Dictionary<int, List<float>> incoming = new();
        private readonly Dictionary<int, (string name, float last)> speakers = new();
        private float nextChatter, nextOrderCall, subtitleUntil, talkStarted;
        private bool talking, greeted;
        private int talkSequence;
        private readonly List<byte> outgoing = new();
        private readonly float[] micBuffer = new float[RadioMic.Rate];
        private int lastOffers;

        /// <summary>When off, the radio is silent: no dispatcher and no other drivers.</summary>
        public bool Enabled
        {
            get => PlayerPrefs.GetInt("radio.on", 1) == 1;
            set
            {
                PlayerPrefs.SetInt("radio.on", value ? 1 : 0);
                if (!value)
                {
                    queue.Clear();
                    source.Stop();
                    subtitleRoot.SetActive(false);
                }
                Refresh();
            }
        }

        public bool Talking => talking;
        /// <summary>Raised with each line the radio plays, for tests.</summary>
        public event Action<string> Played;

        private void Awake() => Instance = this;

        private void OnDestroy()
        {
            if (CityEvents.Instance != null) CityEvents.Instance.Started -= OnEvent;
            if (Instance == this) Instance = null;
            if (talking) RadioMic.Stop();
        }

        private void Start()
        {
            squelch = Synth.Burst("Squelch", 0.12f, 30f, 0.35f, 0.8f);
            toggleButton.onClick.AddListener(() => Enabled = !Enabled);
            if (CityEvents.Instance != null) CityEvents.Instance.Started += OnEvent;
            subtitleRoot.SetActive(false);
            nextChatter = Time.time + UnityEngine.Random.Range(60f, 110f);
            nextOrderCall = Time.time + 150f;
            Refresh();
        }

        private void Refresh()
        {
            toggleIcon.color = Enabled ? On : Off;
        }

        // ------------------------------------------------------------ dispatcher and chatter
        public bool Say(string key)
        {
            if (!Enabled) return false;
            int k = Array.FindIndex(lines, l => l.key == key);
            if (k < 0) return false;
            Line line = lines[k];
            AudioClip clip = GameSettings.Language == Language.English ? line.en : line.ru;
            string who = Localization.Get(line.driver ? "radio.driver" : "radio.dispatcher");
            queue.Enqueue((who + ": " + Localization.Get("radio." + key), clip));
            return true;
        }

        private void OnEvent(CityEvents.Happening h)
        {
            string key = h.Kind switch
            {
                EventKind.RushHour => "rushhour", EventKind.Night => "night", EventKind.Concert => "concert", EventKind.Football => "football",
                EventKind.Sale => "sale", EventKind.NewYear => "newyear", EventKind.Navruz => "navruz",
                _ => WeatherSystem.Instance != null && WeatherSystem.Instance.Kind == WeatherKind.Snow ? "snow" : "badweather",
            };
            Say(key);
        }

        private void Update()
        {
            bool driving = !GameManager.InMenu && GameManager.Instance != null && !GameManager.Instance.IsPaused;
            Keyboard keys = Keyboard.current;
            if (driving && keys != null && keys.nKey.wasPressedThisFrame) Enabled = !Enabled;

            if (driving && !greeted)
            {
                greeted = true;
                Say("hello");
            }
            if (driving && Time.time > nextChatter)
            {
                nextChatter = Time.time + UnityEngine.Random.Range(80f, 160f);
                if (queue.Count == 0 && !source.isPlaying) Say("chatter" + UnityEngine.Random.Range(1, 7));
            }
            TaxiOrderManager orders = TaxiOrderManager.Instance;
            if (orders != null)
            {
                int offers = orders.Offers.Count;
                if (driving && offers > lastOffers && orders.State == TripState.Free && Time.time > nextOrderCall)
                {
                    nextOrderCall = Time.time + UnityEngine.Random.Range(180f, 300f);
                    Say("order");
                }
                lastOffers = offers;
            }

            if (!source.isPlaying && queue.Count > 0)
            {
                (string text, AudioClip clip) = queue.Dequeue();
                Show(text, clip != null ? clip.length + 0.6f : 4f);
                if (clip != null)
                {
                    source.clip = clip;
                    source.Play();
                }
                Played?.Invoke(text);
            }
            if (subtitleRoot.activeSelf && Time.unscaledTime > subtitleUntil && !source.isPlaying) subtitleRoot.SetActive(false);

            UpdateTalk(driving, keys);
            FinishSilentSpeakers();
        }

        private void Show(string text, float seconds)
        {
            subtitle.text = text;
            subtitleRoot.SetActive(true);
            subtitleUntil = Time.unscaledTime + seconds;
        }

        // ------------------------------------------------------------ talking to other players
        private void UpdateTalk(bool driving, Keyboard keys)
        {
            MultiplayerClient net = MultiplayerClient.Instance;
            bool online = net != null && net.InCity;
            if (talkButton.gameObject.activeSelf != online) talkButton.gameObject.SetActive(online);
            bool want = online && driving && Enabled && (talkButton.IsHeld || (keys != null && keys.bKey.isPressed));
            if (want && !talking && RadioMic.State != RadioMic.Status.Refused)
            {
                talking = RadioMic.Start();
                talkStarted = Time.unscaledTime;
                talkSequence++;
                outgoing.Clear();
                if (talking && squelch != null) source.PlayOneShot(squelch, 0.5f);
            }
            if (talking)
            {
                int n = RadioMic.Read(micBuffer);
                for (int k = 0; k < n; k++) outgoing.Add(RadioMic.Encode(micBuffer[k]));
                bool stop = !want || Time.unscaledTime - talkStarted > MaxTalk;
                if (outgoing.Count >= RadioMic.Rate * ChunkSeconds || stop)
                {
                    net?.SendVoice(Convert.ToBase64String(outgoing.ToArray()), stop, talkSequence);
                    outgoing.Clear();
                }
                if (stop)
                {
                    talking = false;
                    RadioMic.Stop();
                }
            }
            talkIcon.color = talking ? Live : RadioMic.State == RadioMic.Status.Refused ? Off : On;
        }

        /// <summary>A piece of another driver's message; it plays once they let go of the button.</summary>
        public void Hear(int pid, string name, string data, bool end)
        {
            if (!Enabled || string.IsNullOrEmpty(data) && !end) return;
            if (!incoming.TryGetValue(pid, out List<float> samples)) incoming[pid] = samples = new List<float>();
            if (!string.IsNullOrEmpty(data))
            {
                byte[] bytes;
                try
                {
                    bytes = Convert.FromBase64String(data);
                }
                catch (FormatException)
                {
                    return;
                }
                foreach (byte b in bytes) samples.Add(RadioMic.Decode(b));
            }
            speakers[pid] = (name, Time.unscaledTime);
            if (samples.Count > 0 && !end) Show(string.Format(Localization.Get("radio.talking"), name), 1.5f);
            if (end) Finish(pid);
        }

        private void FinishSilentSpeakers()
        {
            foreach (KeyValuePair<int, (string name, float last)> s in new List<KeyValuePair<int, (string, float)>>(speakers))
                if (Time.unscaledTime - s.Value.last > 1.5f) Finish(s.Key);
        }

        private void Finish(int pid)
        {
            if (!incoming.TryGetValue(pid, out List<float> samples) || samples.Count < RadioMic.Rate / 5)
            {
                incoming.Remove(pid);
                speakers.Remove(pid);
                return;
            }
            string name = speakers.TryGetValue(pid, out var s) ? s.name : "?";
            float[] sound = WalkieTalkie(samples.ToArray());
            AudioClip clip = AudioClip.Create("Voice_" + pid, sound.Length, 1, RadioMic.Rate, false);
            clip.SetData(sound, 0);
            queue.Enqueue((name + ": …", clip));
            incoming.Remove(pid);
            speakers.Remove(pid);
        }

        /// <summary>Band-limits, overdrives and hisses a voice so it sounds like it came through a car radio.</summary>
        public static float[] WalkieTalkie(float[] voice)
        {
            var output = new float[voice.Length + RadioMic.Rate / 5];
            float peak = 0.05f;
            foreach (float v in voice) peak = Mathf.Max(peak, Mathf.Abs(v));
            float gain = Mathf.Min(6f, 0.8f / peak);
            // one-pole high pass at ~350 Hz and low pass at ~2.8 kHz
            float hp = 0f, lastIn = 0f, lp = 0f;
            const float a = 0.79f, b = 0.68f;
            var noise = new System.Random(voice.Length);
            for (int k = 0; k < output.Length; k++)
            {
                float x = k < voice.Length ? voice[k] * gain : 0f;
                hp = a * (hp + x - lastIn);
                lastIn = x;
                lp += b * (hp - lp);
                float hiss = (float)(noise.NextDouble() * 2.0 - 1.0) * (k < voice.Length ? 0.03f : 0.25f * (1f - (k - voice.Length) / (float)(RadioMic.Rate / 5)));
                output[k] = (float)Math.Tanh(lp * 2.5f) * 0.85f + hiss;
            }
            return output;
        }
    }
}
