using System;
using TaxiEmpire.SaveSystem;
using UnityEngine;

namespace TaxiEmpire.Economy
{
    /// <summary>Money, experience and reputation of the player.</summary>
    [DefaultExecutionOrder(-60)]
    public sealed class EconomyManager : MonoBehaviour
    {
        public static EconomyManager Instance { get; private set; }

        public EconomyConfig config;

        public int Cash { get; private set; }
        public int Level { get; private set; } = 1;
        /// <summary>Experience inside the current level.</summary>
        public int Xp { get; private set; }
        public int XpToNext => config.XpFor(Level + 1);
        public float Rating { get; private set; } = 5f;
        public int CompletedOrders { get; private set; }

        public event Action Changed;
        public event Action<int> LevelUp;

        public void Earn(int amount)
        {
            Cash += Mathf.Max(0, amount);
            Changed?.Invoke();
        }

        public bool TrySpend(int amount)
        {
            if (amount < 0 || Cash < amount) return false;
            Cash -= amount;
            Changed?.Invoke();
            return true;
        }

        /// <summary>A fine takes what there is; the balance never goes below zero.</summary>
        public void Fine(int amount)
        {
            Cash = Mathf.Max(0, Cash - Mathf.Max(0, amount));
            Changed?.Invoke();
        }

        public void FinishOrder(int pay, int xp, float stars)
        {
            Cash += pay;
            CompletedOrders++;
            Rate(stars);
            Xp += xp;
            while (Xp >= XpToNext)
            {
                Xp -= XpToNext;
                Level++;
                LevelUp?.Invoke(Level);
            }
            Changed?.Invoke();
        }

        /// <summary>Moving average over roughly the last 25 trips.</summary>
        public void Rate(float stars)
        {
            Rating = Mathf.Clamp(Mathf.Lerp(Rating, Mathf.Clamp(stars, 1f, 5f), 0.04f), 1f, 5f);
            Changed?.Invoke();
        }

        private void Awake()
        {
            Instance = this;
            Cash = config.startCash;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        internal void Write(SaveData data) =>
            (data.cash, data.level, data.xp, data.rating, data.completed) = (Cash, Level, Xp, Rating, CompletedOrders);

        internal void Read(SaveData data)
        {
            Cash = Mathf.Max(0, data.cash);
            Level = Mathf.Clamp(data.level, 1, 100);
            Xp = Mathf.Max(0, data.xp);
            Rating = Mathf.Clamp(data.rating, 1f, 5f);
            CompletedOrders = Mathf.Max(0, data.completed);
            Changed?.Invoke();
        }
    }
}
