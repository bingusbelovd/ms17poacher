using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using NuclearOption.UIStyleSystem;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace MS17Poacher
{
    /// <summary>
    /// The Poacher's own cockpit screen. The build kit can only name one of the game's screens, so the aircraft has the T/A-30's; as soon as the game has made that screen for the local pilot, and before any of
    /// its parts start, this puts in the Poacher's start-up video, its front view and its five hardpoints, one box each: the game colours box n by hardpoint number n. The cargo bay is one of the five: its big
    /// store and all four launch boxes have number 0. Only this one copy of the screen is touched, never the game's prefab. Pictures and places: art\screens, brought in by unity\Assets\Mod\Editor\Screens.cs.
    /// Whatever is missing after a game update stays as the game made it.
    /// </summary>
    internal static class Screens
    {
        // imported files are in Source, what the editor step writes itself is in Generated
        private const string Pictures = "Assets/Mod/Source/ms17poacher_screen_", Written = "Assets/Mod/Generated/ms17poacher_screen_";
        private static Sprite front;
        private static VideoClip boot;
        private static (string name, Vector2 at)[] places;
        private static float size;
        private static TacScreen shown;

        public static void OnBundleReady()
        {
            front = ModAssets.Load<Sprite>(Pictures + "front.png");
            boot = ModAssets.Load<VideoClip>(Pictures + "boot.webm");
            TextAsset text = ModAssets.Load<TextAsset>(Written + "boxes.json");
            if (text != null)
            {
                JObject data = JObject.Parse(text.text);
                size = (float)data["size"];
                places = data["boxes"].Select(b => ((string)b["name"], new Vector2((float)b["at"][0], (float)b["at"][1]))).ToArray();
            }
            if (front == null || boot == null || places == null) Log.Error("screens_missing", "front", front != null, "video", boot != null, "boxes", places != null);
        }

        [HarmonyPatch(typeof(Cockpit), "Cockpit_OnAircraftInitialize")]
        private static class OwnScreen
        {
            private static void Postfix(Aircraft ___aircraft, TacScreen ___tacScreen)
            {
                if (___tacScreen == null || Airframe.DriverOf(___aircraft) == null) return;
                shown = ___tacScreen;
                Guard.Run("screen_video", () => PutVideo(___tacScreen));
                Guard.Run("screen_front", () => PutFront(___tacScreen, ___aircraft));
            }
        }

        private static VideoPlayer Player(TacScreen screen)
        {
            BootHandler handler = screen.GetComponentInChildren<BootHandler>(true);
            return handler != null ? Traverse.Create(handler).Field("bootVideoPlayer").GetValue<VideoPlayer>() : null;
        }

        private static void PutVideo(TacScreen screen)
        {
            if (boot == null) return;
            VideoPlayer player = Player(screen);
            if (player == null) { Log.Warn("screen_video_off", "note", "no video player on the game's screen"); return; }
            player.clip = boot;
        }

        /// <summary>The boxes in the order of the hardpoint numbers.</summary>
        private static List<Image> Boxes(PylonIndicator indicator)
        {
            var boxes = new List<Image>();
            if (Traverse.Create(indicator).Field("pylonElementSets").GetValue() is Array sets)
                foreach (object set in sets) boxes.Add(Traverse.Create(set).Field("pylonImages").GetValue<Image[]>()?.FirstOrDefault());
            return boxes;
        }

        private static void PutFront(TacScreen screen, Aircraft aircraft)
        {
            if (front == null || places == null) return;
            PylonIndicator indicator = screen.GetComponentInChildren<PylonIndicator>(true);
            Image picture = indicator != null ? indicator.GetComponent<Image>() : null;
            List<Image> boxes = indicator != null ? Boxes(indicator) : new List<Image>();
            int used = aircraft.weaponManager.hardpointSets.SelectMany(s => s.hardpoints).Select(h => h.HardpointIndex + 1).DefaultIfEmpty(0).Max();
            // all or nothing: our outline with the other aircraft's boxes would tell the pilot something wrong
            if (picture == null || used != places.Length || boxes.Count < used || boxes.Any(b => b == null || b.transform.parent != picture.transform))
            {
                Log.Warn("screen_front_off", "picture", picture != null, "boxes", boxes.Count, "hardpoints", used, "places", places.Length);
                return;
            }
            picture.sprite = front;
            for (int i = 0; i < boxes.Count; i++)
            {
                boxes[i].gameObject.SetActive(i < places.Length);           // the two the Poacher has no hardpoint for
                if (i >= places.Length) continue;
                boxes[i].name = places[i].name;
                boxes[i].rectTransform.anchoredPosition = places[i].at;
                boxes[i].rectTransform.sizeDelta = new Vector2(size, size);
            }
        }

        private static string F(double value, string format) => value.ToString(format, System.Globalization.CultureInfo.InvariantCulture);

        private static string State(Color c)
        {
            bool Is(Color other) => Mathf.Abs(c.r - other.r) + Mathf.Abs(c.g - other.g) + Mathf.Abs(c.b - other.b) < .02f;
            ColorTheme theme = ThemeManager.Active.ColorTheme;
            return Is(theme.AllClear) ? "loaded" : Is(theme.Alert) ? "empty" : Is(Color.gray) ? "none" : "#" + ColorUtility.ToHtmlStringRGB(c);
        }

        /// <summary>For the scripted test runs: what the screen of the local pilot shows now.</summary>
        internal static string Report()
        {
            if (shown == null) return "no screen";
            VideoPlayer player = Player(shown);
            PylonIndicator indicator = shown.GetComponentInChildren<PylonIndicator>(true);
            string video = player == null ? "none" : $"{(player.clip != null ? player.clip.name : "none")} length={F(player.length, "0.0")} speed={F(player.playbackSpeed, "0.00")} playing={player.isPlaying} frame={player.frame}";
            string boxes = indicator == null ? "none" : string.Join(" ", Boxes(indicator).Where(b => b.gameObject.activeSelf).Select(b => $"{b.name}:{State(b.color)}"));
            return $"video={video}; front={(indicator != null ? indicator.GetComponent<Image>().sprite.name : "none")}; boxes={boxes}";
        }
    }
}
