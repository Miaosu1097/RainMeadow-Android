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
            orig(box);

            try
            {
                bool editing = (bool)Editing.GetValue(box);
                if (activeBox == box)
                {
                    var status = keyboard.status;
                    bool cancel = status == TouchScreenKeyboard.Status.Canceled || Input.GetKeyDown(KeyCode.Escape);
                    if (!editing && !cancel)
                    {
                        ReleaseKeyboard(box);
                        return;
                    }
                    string text = cancel ? initialText : keyboard.text;
                    if (text != null && box.value != text)
                        box.value = text.Replace("\r", "").Replace("\n", "");
                    if (cancel || status != TouchScreenKeyboard.Status.Visible)
                    {
                        Editing.SetValue(box, false);
                        ReleaseKeyboard(box);
                    }
                }
                else if (!wasEditing && editing)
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
