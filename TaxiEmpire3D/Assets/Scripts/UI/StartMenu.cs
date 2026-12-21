using System;
using TaxiEmpire.Core;
using TaxiEmpire.Online;
using TaxiEmpire.SaveSystem;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TaxiEmpire.UI
{
    /// <summary>First screen: log in or register, then drive alone or race other drivers for clients in the shared city.</summary>
    public sealed class StartMenu : MonoBehaviour
    {
        [Serializable]
        public sealed class View
        {
            public GameObject root, form, ready;
            public Text formTitle, greeting, status;
            public InputField nameField, passwordField;
            public Button enterButton, switchButton, guestButton;
            public Text enterText, switchText;
            public Button singleButton, multiButton, logoutButton, languageButton;
            public Text languageText;
        }

        private static readonly Color Good = new(0.55f, 0.85f, 1f, 1f);
        private static readonly Color Bad = new(1f, 0.5f, 0.4f, 1f);

        public static StartMenu Instance { get; private set; }

        [SerializeField] private View view;
        [SerializeField] private GameObject driving;

        private bool creating, joining, wakingShown;
        private float joinStarted;

        public bool IsOpen => view.root.activeSelf;

        private void Awake() => Instance = this;

        private void Start()
        {
            view.enterButton.onClick.AddListener(Enter);
            view.switchButton.onClick.AddListener(() =>
            {
                creating = !creating;
                Refresh();
            });
            view.guestButton.onClick.AddListener(PlayAsGuest);
            view.singleButton.onClick.AddListener(() => Play(false, false));
            view.multiButton.onClick.AddListener(() => Play(true, false));
            view.logoutButton.onClick.AddListener(() =>
            {
                MultiplayerClient.Instance.Leave();
                Account.Instance.Logout();
                Say("menu.logged_out", Good);
                Refresh();
            });
            view.languageButton.onClick.AddListener(() =>
                GameSettings.Language = (Language)(((int)GameSettings.Language + 1) % Enum.GetValues(typeof(Language)).Length));
            view.passwordField.onSubmit.AddListener(_ => Enter());
            Account.Instance.Changed += Refresh;
            GameSettings.Changed += Refresh;
            MultiplayerClient.Instance.Changed += OnNetwork;
            MultiplayerClient.Instance.Dropped += OnDropped;
            Open();
            if (Account.Instance.LoggedIn)
            {
                Say("menu.checking", Good);
                Account.Instance.Refresh(problem =>
                {
                    if (problem != null) Say(problem, Bad);
                    else view.status.text = "";
                    Refresh();
                });
            }
        }

        private void OnDestroy()
        {
            GameSettings.Changed -= Refresh;
            if (Account.Instance != null) Account.Instance.Changed -= Refresh;
            if (MultiplayerClient.Instance != null)
            {
                MultiplayerClient.Instance.Changed -= OnNetwork;
                MultiplayerClient.Instance.Dropped -= OnDropped;
            }
            if (Instance == this) Instance = null;
            GameManager.InMenu = false;
        }

        public void Open()
        {
            if (GameManager.Instance != null) GameManager.Instance.SetPaused(false);
            view.root.SetActive(true);
            driving.SetActive(false);
            GameManager.InMenu = true;
            joining = false;
            Refresh();
        }

        private void Close()
        {
            view.root.SetActive(false);
            driving.SetActive(true);
            GameManager.InMenu = false;
            joining = false;
        }

        /// <summary>From the pause menu: save, leave the shared city and come back here.</summary>
        public void BackToMenu()
        {
            if (SaveManager.Instance != null) SaveManager.Instance.Save();
            MultiplayerClient.Instance.Leave();
            Account.Instance.Flush();
            Open();
        }

        private void Enter()
        {
            Account account = Account.Instance;
            if (account.Busy) return;
            string name = view.nameField.text.Trim();
            if (name.Length < 3)
            {
                Say("net.bad_name", Bad);
                return;
            }
            if (view.passwordField.text.Length < 6)
            {
                Say("net.bad_password", Bad);
                return;
            }
            Say("menu.connecting", Good);
            account.Enter(name, view.passwordField.text, creating, problem =>
            {
                view.passwordField.text = "";
                if (problem != null) Say(problem, Bad);
                else Say(creating ? "menu.registered" : "menu.welcome_back", Good);
                creating = false;
                Refresh();
            });
        }

        /// <summary>Single player without an account; the career stays on this device.</summary>
        public void PlayAsGuest() => Play(false, true);

        /// <summary>The shared city; needs an account.</summary>
        public void PlayTogether() => Play(true, false);

        private void Play(bool together, bool guest)
        {
            if (Account.Instance.Busy || joining) return;
            Account account = Account.Instance;
            bool online = !guest && account.LoggedIn;
            SaveManager.Instance.Begin(online ? account.Name : "", online ? account.Career : null);
            if (!together)
            {
                Close();
                return;
            }
            joining = true;
            joinStarted = Time.unscaledTime;
            Say("menu.joining", Good);
            MultiplayerClient.Instance.Join();
            Refresh();
        }

        private void OnNetwork()
        {
            if (joining && MultiplayerClient.Instance.InCity) Close();
        }

        private void OnDropped(string why)
        {
            if (!IsOpen) Open();
            joining = false;
            Say(why, Bad);
            Refresh();
        }

        private void Update()
        {
            ServerConfig.Typing(IsOpen && (view.nameField.isFocused || view.passwordField.isFocused));
            if (!IsOpen) return;
            Account account = Account.Instance;
            bool slow = (account.Busy && account.Waking) || (joining && Time.unscaledTime - joinStarted > 4f);
            if (slow && !wakingShown)
            {
                Say("menu.waking", Good);
                wakingShown = true;
            }

            Keyboard keys = Keyboard.current;
            if (keys == null || !view.form.activeSelf) return;
            if (keys.tabKey.wasPressedThisFrame)
            {
                InputField next = view.nameField.isFocused ? view.passwordField : view.nameField;
                next.ActivateInputField();
                next.Select();
            }
            if (keys.enterKey.wasPressedThisFrame && view.nameField.isFocused) view.passwordField.ActivateInputField();
        }

        private void Refresh()
        {
            Account account = Account.Instance;
            bool loggedIn = account.LoggedIn;
            view.form.SetActive(!loggedIn);
            view.ready.SetActive(loggedIn);
            view.formTitle.text = Localization.Get(creating ? "menu.register_title" : "menu.login_title");
            view.enterText.text = Localization.Get(creating ? "menu.register" : "menu.login");
            view.switchText.text = Localization.Get(creating ? "menu.have_account" : "menu.no_account");
            view.greeting.text = loggedIn ? string.Format(Localization.Get("menu.hello"), account.Name) : "";
            view.languageText.text = Localization.Get("language.name");
            bool idle = !account.Busy && !joining;
            view.enterButton.interactable = idle;
            view.singleButton.interactable = idle;
            view.multiButton.interactable = idle;
            view.guestButton.interactable = idle;
            if (loggedIn && string.IsNullOrEmpty(view.nameField.text)) view.nameField.text = account.Name;
        }

        private void Say(string key, Color color)
        {
            view.status.text = Localization.Get(key);
            view.status.color = color;
            wakingShown = false;
        }

#if UNITY_EDITOR
        public void Configure(View references, GameObject drivingGroup) => (view, driving) = (references, drivingGroup);
#endif
    }
}
