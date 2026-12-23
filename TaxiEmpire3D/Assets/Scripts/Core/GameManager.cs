using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TaxiEmpire.Core
{
    /// <summary>Game-wide state: pause, frame rate, volume, window and graphics level.</summary>
    [DefaultExecutionOrder(-100)]
    public sealed class GameManager : MonoBehaviour
    {
        private static readonly int GlassRefract = Shader.PropertyToID("_GlassRefract");

        public static GameManager Instance { get; private set; }

        private RenderPipelineAsset originalPipeline;
        private UniversalRenderPipelineAsset pipeline;

        public bool IsPaused { get; private set; }

        /// <summary>The start menu is open: keys type into its fields instead of driving.</summary>
        public static bool InMenu { get; set; }

        public event Action<bool> PauseChanged;

        private static readonly List<Func<bool>> closers = new();

        /// <summary>A panel that Esc closes before it pauses the game; the closer returns true when it closed something.</summary>
        public static void AddCloser(Func<bool> close) => closers.Add(close);

        public static void RemoveCloser(Func<bool> close) => closers.Remove(close);

        /// <summary>Closes the most recently added open panel; false when none was open.</summary>
        public static bool CloseOpenPanel()
        {
            for (int k = closers.Count - 1; k >= 0; k--)
                if (closers[k]()) return true;
            return false;
        }

        public void SetPaused(bool paused)
        {
            if (IsPaused == paused) return;
            IsPaused = paused;
            Time.timeScale = paused ? 0f : 1f;
            AudioListener.pause = paused;
            PauseChanged?.Invoke(paused);
        }

        /// <summary>The game runs in a browser tab: the window, frame pacing and quitting belong to the browser.</summary>
        public static bool IsWeb => Application.platform == RuntimePlatform.WebGLPlayer;

        public void ToggleFullScreen()
        {
            if (IsWeb)
            {
                Screen.fullScreen = !Screen.fullScreen;
                return;
            }
            if (Screen.fullScreen) Screen.SetResolution(1280, 720, FullScreenMode.Windowed);
            else UseNativeResolution();
        }

        private static void UseNativeResolution()
        {
            DisplayInfo display = Screen.mainWindowDisplayInfo;
            Screen.SetResolution(display.width, display.height, FullScreenMode.FullScreenWindow);
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            QualitySettings.vSyncCount = 0;

            // Version 0.1 opened in a small window; switch to the sharp native picture once.
            if (!Application.isMobilePlatform && !Application.isEditor && !IsWeb && !PlayerPrefs.HasKey("display.native"))
            {
                PlayerPrefs.SetInt("display.native", 1);
                UseNativeResolution();
            }

            // Work on a copy so changing graphics at runtime never edits the project asset.
            originalPipeline = QualitySettings.renderPipeline;
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset source)
            {
                pipeline = Instantiate(source);
                QualitySettings.renderPipeline = pipeline;
            }
            GameSettings.Changed += ApplySettings;
            ApplySettings();
        }

        private void OnDestroy()
        {
            if (Instance != this) return;
            GameSettings.Changed -= ApplySettings;
            QualitySettings.renderPipeline = originalPipeline;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            Instance = null;
        }

        private void OnApplicationPause(bool sentToBackground)
        {
            if (sentToBackground && Application.isMobilePlatform) SetPaused(true);
        }

        private void ApplySettings()
        {
            AudioListener.volume = GameSettings.Volume;
            GraphicsLevel level = GameSettings.Graphics;
            Application.targetFrameRate = IsWeb ? -1 : level == GraphicsLevel.Low && Application.isMobilePlatform ? 30 : 60;
            QualitySettings.lodBias = level switch { GraphicsLevel.Low => 0.7f, GraphicsLevel.High => 1.6f, _ => IsWeb ? 0.75f : 1.1f };
            QualitySettings.anisotropicFiltering = level == GraphicsLevel.Low ? AnisotropicFiltering.Enable : AnisotropicFiltering.ForceEnable;

            Camera view = Camera.main;
            if (view != null)
            {
                UniversalAdditionalCameraData data = view.GetUniversalAdditionalCameraData();
                data.antialiasing = level == GraphicsLevel.High
                    ? AntialiasingMode.SubpixelMorphologicalAntiAliasing
                    : AntialiasingMode.FastApproximateAntialiasing;
                data.antialiasingQuality = AntialiasingQuality.Medium;
                view.farClipPlane = level switch { GraphicsLevel.Low => 420f, GraphicsLevel.High => 900f, _ => IsWeb ? 450f : 620f };
            }
            if (pipeline == null) return;
            pipeline.renderScale = level switch { GraphicsLevel.Low => 0.75f, GraphicsLevel.High => 1f, _ => 0.9f };
            pipeline.upscalingFilter = UpscalingFilterSelection.FSR;
            pipeline.shadowDistance = level switch { GraphicsLevel.Low => 35f, GraphicsLevel.High => 130f, _ => IsWeb ? 50f : 75f };
            pipeline.mainLightShadowmapResolution = level switch { GraphicsLevel.Low => 1024, GraphicsLevel.High => 4096, _ => 2048 };
            pipeline.msaaSampleCount = level == GraphicsLevel.Low ? 1 : 4;
            bool refraction = level == GraphicsLevel.High && !Application.isMobilePlatform;
            pipeline.supportsCameraOpaqueTexture = refraction;
            Shader.SetGlobalFloat(GlassRefract, refraction ? 1f : 0f);
        }
    }
}
