namespace WinPanel.Services;

public enum SwitcherStep { Next, Previous, Left, Right, Up, Down, Choose, Cancel }

/// <summary>
/// Turns Alt + Tab and the keys pressed while Alt stays down into steps for the app switcher. Ctrl + Alt + Tab stays with Windows.
/// Only the thread of <see cref="WindowsKeys"/> uses this, except where noted.
/// </summary>
public sealed class SwitcherKeys
{
    private const int Tab = 0x09, Enter = 0x0D, CapsLock = 0x14, Escape = 0x1B, Left = 0x25, Up = 0x26, Right = 0x27, Down = 0x28,
        PrintScreen = 0x2C, LeftWin = 0x5B, RightWin = 0x5C, FirstSpecial = 0xA0, Alt = 0x12, LeftAlt = 0xA4, RightAlt = 0xA5;

    /// <summary>F24. Hardly any keyboard has it, and unlike a key without a name, every app notices that it was pressed together with Alt.</summary>
    public const byte Unused = 0x87;

    private readonly Func<int, bool> _isHeld;
    private readonly Action _pressUnused;
    private readonly HashSet<int> _taken = []; // their releases belong to the presses
    private volatile bool _isOn, _isOpen;

    /// <param name="isHeld">Tells if a key is down, without the press or release that is being handled.</param>
    /// <param name="pressUnused">Presses the <see cref="Unused"/> key.</param>
    public SwitcherKeys(Func<int, bool> isHeld, Action pressUnused) => (_isHeld, _pressUnused) = (isHeld, pressUnused);

    /// <summary>Raised on another thread. True means that the key repeats because it is held down.</summary>
    public event Action<SwitcherStep, bool>? Pressed;

    /// <summary>Can be set from any thread.</summary>
    public bool IsOn
    {
        get => _isOn;
        set
        {
            _isOn = value;
            if (!value) _isOpen = false;
        }
    }

    /// <summary>Tells that someone chose with the mouse, or that the switcher closed by itself. Can be called from any thread.</summary>
    public void Close() => _isOpen = false;

    /// <summary>Returns true to keep the key from everything else.</summary>
    public bool Takes(int key, bool isDown)
    {
        if (key == Unused) return false;
        if (!isDown)
        {
            // Apps know that Alt went down, so they have to know that it went up.
            bool isLastAlt = key == Alt || (key == LeftAlt && !_isHeld(RightAlt)) || (key == RightAlt && !_isHeld(LeftAlt));
            if (_isOpen && isLastAlt) Finish(SwitcherStep.Choose);
            return _taken.Remove(key);
        }

        bool isRepeat = _taken.Contains(key);
        if (!_isOpen)
        {
            if (isRepeat) return true; // still held after the switcher closed
            if (!_isOn || key != Tab || !IsOnlyAltHeld()) return false;
            _isOpen = true;
        }
        else if (key is >= FirstSpecial or PrintScreen or CapsLock or LeftWin or RightWin) return false; // such as Shift and volume
        if (!isRepeat && _isHeld(key)) return true; // an app knows that it went down, so its release must get there

        _taken.Add(key);
        switch (key)
        {
            case Tab:
                // To Windows and apps, Alt now seems pressed by itself, which would open a menu. With Shift, it would change the keyboard language.
                if (!isRepeat) _pressUnused();
                Pressed?.Invoke(_isHeld(0x10) ? SwitcherStep.Previous : SwitcherStep.Next, isRepeat);
                break;
            case Left: Pressed?.Invoke(SwitcherStep.Left, isRepeat); break;
            case Right: Pressed?.Invoke(SwitcherStep.Right, isRepeat); break;
            case Up: Pressed?.Invoke(SwitcherStep.Up, isRepeat); break;
            case Down: Pressed?.Invoke(SwitcherStep.Down, isRepeat); break;
            case Enter: Finish(SwitcherStep.Choose); break;
            case Escape: Finish(SwitcherStep.Cancel); break;
        }
        return true;
    }

    private void Finish(SwitcherStep step)
    {
        _isOpen = false;
        Pressed?.Invoke(step, false);
    }

    private bool IsOnlyAltHeld()
    {
        const int control = 0x11;
        return _isHeld(Alt) && !_isHeld(control) && !_isHeld(LeftWin) && !_isHeld(RightWin);
    }
}
