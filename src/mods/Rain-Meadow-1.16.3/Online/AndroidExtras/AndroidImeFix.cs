using System;
using System.Reflection;
using Menu.Remix.MixedUI;
using UnityEngine;
using TextBoxHooks = On.Menu.Remix.MixedUI.OpTextBox;

namespace RainMeadow
{
    internal static class AndroidImeFix
    {
        private static readonly PropertyInfo Editing = typeof(OpTextBox).GetProperty(
            "_KeyboardOn", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        private static bool installed;
        private static OpTextBox activeBox;
        private static TouchScreenKeyboard keyboard;
        private static string initialText;

        internal static void Install()
        {
            if (installed || Application.platform != RuntimePlatform.Android) return;
            if (Editing == null || !Editing.CanWrite)
                throw new MissingMemberException(typeof(OpTextBox).FullName, "_KeyboardOn");

            TextBoxHooks.KeyboardAccept += AcceptCharacter;
            TextBoxHooks.Update += UpdateTextBox;
            TextBoxHooks.Deactivate += (orig, box) => { try { orig(box); } finally { ReleaseKeyboard(box); } };
            TextBoxHooks.Unload += (orig, box) => { try { orig(box); } finally { ReleaseKeyboard(box); } };
            installed = true;
        }

        // The optional AndroidIME 0.1.1 plugin hooks these same Remix fields and
        // owns a Java dialog. It can be loaded but disabled or fail to install.
        private static bool StandaloneHandlesRemix()
        {
            if (!BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue("rwandroid.ime", out var info)
                || info.Instance == null || !info.Instance.isActiveAndEnabled) return false;
            var installedFlag = info.Instance.GetType().GetField("initialized", BindingFlags.Instance | BindingFlags.NonPublic);
            return installedFlag?.GetValue(info.Instance) is true;
        }

        private static void AcceptCharacter(TextBoxHooks.orig_KeyboardAccept orig, OpTextBox box, char input)
        {
            // TypingHandler also delivers the native IME input as individual characters.
            if (box != activeBox) orig(box, input);
        }

        private static void ReleaseKeyboard(OpTextBox box)
        {
            if (box != activeBox) return;
            var closing = keyboard;
            activeBox = null;
            keyboard = null;
            initialText = null;
            if (closing != null) closing.active = false;
        }

        private static void UpdateTextBox(TextBoxHooks.orig_Update orig, OpTextBox box)
        {
            bool wasEditing = (bool)Editing.GetValue(box);
            bool finished = false;
            if (activeBox == box)
            {
                try
                {
                    // The original update can close the field and normalize numbers.
                    // Give it the final native text (or the original on cancel) first.
                    var status = keyboard.status;
                    bool cancel = status == TouchScreenKeyboard.Status.Canceled || Input.GetKeyDown(KeyCode.Escape);
                    if (wasEditing || cancel || status == TouchScreenKeyboard.Status.Done)
                    {
                        string text = cancel ? initialText : keyboard.text;
                        if (text != null && box.value != text)
                            box.value = text.Replace("\r", "").Replace("\n", "");
                    }
                    finished = cancel || status != TouchScreenKeyboard.Status.Visible;
                }
                catch (Exception e)
                {
                    ReleaseKeyboard(box);
                    UnityEngine.Debug.LogError("[AndroidExtras] text input failed: " + e);
                }
            }

            orig(box);

            try
            {
                bool editing = (bool)Editing.GetValue(box);
                if (activeBox == box)
                {
                    if (finished && editing)
                        Editing.SetValue(box, false);
                    if (finished || !editing)
                        ReleaseKeyboard(box);
                }
                else if (!wasEditing && editing && !StandaloneHandlesRemix())
                {
                    if (activeBox != null)
                    {
                        Editing.SetValue(activeBox, false);
                        ReleaseKeyboard(activeBox);
                    }
                    var layout = box.accept == OpTextBox.Accept.Int ? TouchScreenKeyboardType.NumberPad
                        : box.accept == OpTextBox.Accept.Float ? TouchScreenKeyboardType.NumbersAndPunctuation
                        : TouchScreenKeyboardType.Default;
                    var opened = TouchScreenKeyboard.Open(box.value, layout,
                        autocorrection: false, multiline: false, secure: box.password, alert: false,
                        textPlaceholder: "", characterLimit: Math.Max(0, box.maxLength));
                    if (opened != null)
                    {
                        keyboard = opened;
                        initialText = box.value;
                        activeBox = box;
                    }
                }
            }
            catch (Exception e)
            {
                ReleaseKeyboard(box);
                UnityEngine.Debug.LogError("[AndroidExtras] text input failed: " + e);
            }
        }
    }
}
