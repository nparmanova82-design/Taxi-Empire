using System;
using System.Collections;
using System.Text;
using TaxiEmpire.SaveSystem;
using UnityEngine;
using UnityEngine.Networking;

namespace TaxiEmpire.Online
{
    /// <summary>Login, registration and the career kept on the game server. Passwords are sent once and never stored.</summary>
    public sealed class Account : MonoBehaviour
    {
        private const string TokenKey = "account.token", NameKey = "account.name";
        private const float UploadEvery = 20f;

        public static Account Instance { get; private set; }

        private string token;
        private SaveData pendingUpload;
        private float nextUpload;
        private bool uploading;
        private float requestStarted;

        public string Name { get; private set; }
        public string Token => token;
        public bool LoggedIn => !string.IsNullOrEmpty(token);
        /// <summary>The career the server returned at the last login, or null for a new account.</summary>
        public SaveData Career { get; private set; }
        public long OnlineEarned { get; private set; }
        public int OnlineOrders { get; private set; }
        public bool Busy { get; private set; }
        /// <summary>A free server sleeps when nobody plays and needs up to a minute to wake up.</summary>
        public bool Waking => Busy && Time.unscaledTime - requestStarted > 4f;

        public event Action Changed;

        private void Awake()
        {
            Instance = this;
            token = PlayerPrefs.GetString(TokenKey, "");
            Name = PlayerPrefs.GetString(NameKey, "");
            SaveManager.Saved += Queue;
        }

        private void OnDestroy()
        {
            SaveManager.Saved -= Queue;
            if (Instance == this) Instance = null;
        }

        // ------------------------------------------------------------ account
        /// <summary>Registers or logs in; <paramref name="done"/> gets null or a localisation key of the problem.</summary>
        public void Enter(string name, string password, bool create, Action<string> done)
        {
            if (Busy) return;
            string body = JsonUtility.ToJson(new Credentials { name = name.Trim(), password = password });
            StartCoroutine(Request(create ? "/api/register" : "/api/login", "POST", body, false, (code, text) =>
            {
                LoginReply reply = Parse<LoginReply>(text);
                if (code == 200 && reply != null && !string.IsNullOrEmpty(reply.token))
                {
                    Remember(reply.token, reply.name);
                    Refresh(done);
                    return;
                }
                done(Problem(code, reply?.error));
            }));
        }

        /// <summary>Checks the saved login and fetches the career.</summary>
        public void Refresh(Action<string> done)
        {
            if (!LoggedIn)
            {
                done("net.login");
                return;
            }
            StartCoroutine(Request("/api/me", "GET", null, true, (code, text) =>
            {
                MeReply me = Parse<MeReply>(text);
                if (code == 200 && me != null)
                {
                    Name = me.name;
                    Career = me.has_career ? me.career : null;
                    (OnlineEarned, OnlineOrders) = (me.earned, me.orders);
                    PlayerPrefs.SetString(NameKey, Name);
                    Changed?.Invoke();
                    done(null);
                    return;
                }
                if (code == 401) Forget();
                done(Problem(code, null));
            }));
        }

        public void Logout()
        {
            if (LoggedIn) StartCoroutine(Request("/api/logout", "POST", "{}", true, (_, _) => { }));
            Flush();
            Forget();
        }

        public void Forget()
        {
            token = "";
            Career = null;
            PlayerPrefs.DeleteKey(TokenKey);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        private void Remember(string newToken, string name)
        {
            token = newToken;
            Name = name;
            PlayerPrefs.SetString(TokenKey, token);
            PlayerPrefs.SetString(NameKey, name);
            PlayerPrefs.Save();
        }

        // ------------------------------------------------------------ career on the server
        private void Queue(SaveData data)
        {
            if (!LoggedIn) return;
            pendingUpload = data;
        }

        /// <summary>Sends the newest career now, for example before leaving the game.</summary>
        public void Flush()
        {
            if (pendingUpload == null || !LoggedIn) return;
            nextUpload = 0f;
            Upload();
        }

        private void Update()
        {
            if (pendingUpload != null && !uploading && Time.unscaledTime >= nextUpload) Upload();
        }

        private void Upload()
        {
            if (uploading) return;
            string body = JsonUtility.ToJson(new CareerUpload { data = pendingUpload });
            pendingUpload = null;
            uploading = true;
            nextUpload = Time.unscaledTime + UploadEvery;
            StartCoroutine(Request("/api/career", "PUT", body, true, (code, _) =>
            {
                uploading = false;
                if (code == 401) Forget();
            }, quiet: true));
        }

        private void OnApplicationQuit() => Flush();

        // ------------------------------------------------------------ HTTP
        private IEnumerator Request(string path, string method, string body, bool authorised, Action<long, string> done, bool quiet = false)
        {
            if (!quiet)
            {
                Busy = true;
                requestStarted = Time.unscaledTime;
                Changed?.Invoke();
            }
            using var request = new UnityWebRequest(ServerConfig.Url + path, method)
            {
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = 90,
            };
            if (body != null)
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                request.SetRequestHeader("Content-Type", "application/json");
            }
            if (authorised) request.SetRequestHeader("Authorization", "Bearer " + token);
            yield return request.SendWebRequest();
            long code = request.result is UnityWebRequest.Result.ConnectionError ? 0 : request.responseCode;
            string text = request.downloadHandler?.text ?? "";
            if (!quiet)
            {
                Busy = false;
                Changed?.Invoke();
            }
            done(code, text);
        }

        private static T Parse<T>(string text) where T : class
        {
            if (string.IsNullOrEmpty(text) || text[0] != '{') return null;
            try
            {
                return JsonUtility.FromJson<T>(text);
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        private static string Problem(long code, string error) => error switch
        {
            "name_taken" => "net.name_taken",
            "wrong_login" => "net.wrong_login",
            "bad_name" => "net.bad_name",
            "bad_password" => "net.bad_password",
            "slow_down" => "net.slow_down",
            _ => code == 0 || code >= 500 ? "net.offline" : "net.error",
        };
    }
}
