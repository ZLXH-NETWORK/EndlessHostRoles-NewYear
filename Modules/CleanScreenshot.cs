using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;

namespace EHR.Modules;

internal static class CleanScreenshot
{
    private static bool Capturing;

    public static void TryCapture()
    {
        if (Capturing || !OperatingSystem.IsWindows() || Main.EnablePhotoMode?.Value != true
            || !HudManager.InstanceExists || !PlayerControl.LocalPlayer) return;
        if ((!GameStates.IsLobby && (!GameStates.IsInTask || !Main.IntroDestroyed)) || ExileController.Instance
            || Minigame.Instance || (MapBehaviour.Instance && MapBehaviour.Instance.IsOpen) || GameSettingMenu.Instance
            || (ClientControlGUI.Instance && ClientControlGUI.Instance.IsOpen))
        {
            Logger.SendInGame(Translator.GetString("CleanScreenshot.Unavailable"));
            return;
        }

        Capturing = true;
        try { Main.Instance.StartCoroutine(Capture()); }
        catch (Exception ex)
        {
            Capturing = false;
            ReportFailure(ex);
        }
    }

    private static IEnumerator Capture()
    {
        List<Renderer> hiddenRenderers = [];
        List<Canvas> hiddenCanvases = [];
        List<(TMP_Text Label, string Text, bool RichText)> playerNames = [];
        HashSet<Renderer> playerNameRenderers = [];
        Texture2D image = null;
        Exception failure = null;

        try
        {
            try
            {
                foreach (PlayerControl player in Main.CachedAllPlayerControls())
                {
                    if (!player || !player.cosmetics || !player.cosmetics.nameText) continue;
                    TMP_Text label = player.cosmetics.nameText;
                    var renderer = label.GetComponent<Renderer>();
                    if (renderer) playerNameRenderers.Add(renderer);
                    if (!label.isActiveAndEnabled || string.IsNullOrWhiteSpace(label.text)) continue;
                    // Don't reveal nametags hidden by gameplay (e.g. camouflage).
                    if (label.text.Contains("<size=0>", StringComparison.OrdinalIgnoreCase)
                        || label.text.Contains("<size=0%>", StringComparison.OrdinalIgnoreCase)) continue;
                    string name = Main.AllClientRealNames.GetValueOrDefault(player.OwnerId);
                    if (string.IsNullOrWhiteSpace(name)) name = Main.AllPlayerNames.GetValueOrDefault(player.PlayerId);
                    if (string.IsNullOrWhiteSpace(name)) name = player.GetRealName();
                    if (string.IsNullOrWhiteSpace(name) || name == label.text) continue;
                    playerNames.Add((label, label.text, label.richText));
                    label.richText = false;
                    label.text = name;
                }

                HideUi(HudManager.Instance.gameObject);
                if (GameStates.IsLobby && GameStartManager.InstanceExists)
                    HideUi(GameStartManager.Instance.gameObject);
                if (PingTrackerUpdatePatch.Instance) HideUi(PingTrackerUpdatePatch.Instance.gameObject);
            }
            catch (Exception ex) { failure = ex; }

            if (failure == null)
            {
                yield return new WaitForEndOfFrame();
                try
                {
                    image = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
                    image.ReadPixels(new Rect(0, 0, image.width, image.height), 0, 0, false);
                }
                catch (Exception ex) { failure = ex; }
            }
        }
        finally
        {
            foreach (var (label, text, richText) in playerNames)
            {
                if (!label) continue;
                label.richText = richText;
                label.text = text;
            }
            foreach (Canvas canvas in hiddenCanvases)
                if (canvas) canvas.enabled = true;
            foreach (Renderer renderer in hiddenRenderers)
                if (renderer) renderer.forceRenderingOff = false;
            Capturing = false;
        }

        try
        {
            if (failure != null) throw failure;
            string path = Save(image);
            Logger.Info($"Screenshot saved: {path}", "CleanScreenshot");
            Logger.SendInGame(Translator.GetString("CleanScreenshot.Saved"));
        }
        catch (Exception ex) { ReportFailure(ex); }
        finally
        {
            if (image) Object.Destroy(image);
        }

        void HideUi(GameObject root)
        {
            foreach (Canvas canvas in root.GetComponentsInChildren<Canvas>(true))
            {
                if (!canvas || !canvas.enabled) continue;
                hiddenCanvases.Add(canvas);
                canvas.enabled = false;
            }

            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
                HideRenderer(renderer);
        }

        void HideRenderer(Renderer renderer)
        {
            if (!renderer || renderer.forceRenderingOff || playerNameRenderers.Contains(renderer)) return;
            hiddenRenderers.Add(renderer);
            renderer.forceRenderingOff = true;
        }
    }

    private static string Save(Texture2D image)
    {
        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (string.IsNullOrWhiteSpace(desktop)) throw new DirectoryNotFoundException("Desktop folder not found.");
        string folder = Path.Combine(desktop, "EHRN游戏截图");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, $"EHRN_{DateTime.Now:yyyy-MM-dd_HH-mm-ss_fff}.png");
        byte[] png = image.EncodeToPNG();
        if (png == null || png.Length == 0) throw new IOException("PNG encoding returned no data.");
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        file.Write(png, 0, png.Length);
        return path;
    }

    private static void ReportFailure(Exception exception)
    {
        Logger.Error(exception.ToString(), "CleanScreenshot");
        Logger.SendInGame(Translator.GetString("CleanScreenshot.Error"));
    }
}
