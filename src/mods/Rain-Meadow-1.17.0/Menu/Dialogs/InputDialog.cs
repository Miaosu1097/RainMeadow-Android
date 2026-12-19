using System;
using Menu;
using Menu.Remix;
using Menu.Remix.MixedUI;
using UnityEngine;

namespace RainMeadow.UI.Dialogs;

public class InputDialog : Dialog
{
    public MenuTabWrapper tabWrapper;

    public event Action<string>? OnConfirm;
    private Action? onCanceled;
    public void SetCanceled(Action cb) => onCanceled = cb;

    public InputDialog(
        ProcessManager manager,
        string text,
        Vector2 size,
        bool forceWrapping = false
    )
        : base(manager)
    {
        Vector2 center = UIUtils.ScreenCenter(manager);

        DialogBox dialogBox = new(
            this,
            dialogPage,
            Translate(text),
            center - (size / 2f),
            size,
            forceWrapping
        );

        tabWrapper = new MenuTabWrapper(this, dialogPage);

        textBox = new(new Configurable<string>(""), center - new Vector2(80f, 15f), 160f)
        {
            accept = OpTextBox.Accept.StringASCII,
            allowSpace = true,
        };
        textBox.OnKeyDown = (Action<char>)Delegate.Combine(new Action<char>(HasPressedEnter), textBox.OnKeyDown);

        SimplerButton continueButton = new(
            this,
            dialogPage,
            Translate("CONFIRM"),
            center - new Vector2(55, 140),
            new Vector2(110f, 30f)
        );
        continueButton.OnClick += (btn) => Enter();
        lastInputButton = new(
            this,
            dialogPage,
            Translate("Last input"),
            center - new Vector2(55f, 95f),
            new Vector2(110f, 30f)
        );
        lastInputButton.buttonBehav.greyedOut = !global::RainMeadow.PePasswordMemory.Has;
        lastInputButton.OnClick += (btn) =>
        {
            try
            {
                string last = global::RainMeadow.PePasswordMemory.Last;
                if (!string.IsNullOrEmpty(last)) textBox.value = last;
            }
            catch { }
        };

        cancelButton = new(
            this,
            dialogPage,
            "Menu_Symbol_Clear_All",
            "",
            center + (size / 2) - new Vector2(40f, 40f)
        );
        cancelButton.OnClick += (btn) => Cancel();

        new UIelementWrapper(tabWrapper, textBox);
        dialogPage.subObjects.AddRange([dialogBox, tabWrapper, continueButton, lastInputButton, cancelButton]);
    }
    private void HasPressedEnter(char input)
    {
        if (textBox._keyboardOn 
            && !string.IsNullOrWhiteSpace(textBox.value) 
            && (input == '\n' || input == '\r')) 
                Enter();
    }
    private void Enter()
    {
        try
        {
            string v = textBox.value;
            if (!string.IsNullOrEmpty(v)) global::RainMeadow.PePasswordMemory.Remember(v);
        }
        catch { }
        if (finished) return;
        finished = true;
        onCanceled = null;
        manager.StopSideProcess(this);
        OnConfirm?.Invoke(textBox.value);
    }
    private void Cancel()
    {
        if (finished) return;
        finished = true;
        manager.StopSideProcess(this);
        var cb = onCanceled; onCanceled = null;
        try { cb?.Invoke(); } catch { }
    }
    public override void Update()
    {
        base.Update();
        try
        {
            if (lastInputButton != null)
                lastInputButton.buttonBehav.greyedOut = !global::RainMeadow.PePasswordMemory.Has;
            // 手机端输入框打开键盘时，第一次点关闭按钮可能被系统/输入焦点吞掉，这里直接检测触摸按下立即关闭。
            if (!finished && Input.touchCount > 0 && cancelButton != null)
            {
                Rect area = Screen.safeArea;
                if (area.width <= 1f || area.height <= 1f) area = new Rect(0f, 0f, Screen.width, Screen.height);
                float x = cancelButton.DrawX(1f), y = cancelButton.DrawY(1f);
                Vector2 sz = cancelButton.DrawSize(1f);
                for (int i = 0; i < Input.touchCount; i++)
                {
                    Touch t = Input.GetTouch(i);
                    if (t.phase != TouchPhase.Began) continue;
                    Vector2 p = new Vector2(
                        (t.position.x - area.xMin) * Futile.screen.pixelWidth / area.width,
                        (t.position.y - area.yMin) * Futile.screen.pixelHeight / area.height);
                    if (p.x >= x - 10f && p.x <= x + sz.x + 10f && p.y >= y - 10f && p.y <= y + sz.y + 10f)
                    {
                        Cancel();
                        break;
                    }
                }
            }
        }
        catch { }
    }
    private readonly OpTextBox textBox;
    private SimplerButton? lastInputButton;
    private SimplerSymbolButton? cancelButton;
    private bool finished;
}
