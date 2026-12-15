using Godot;
using PrimalFrontier.Game.Core;

namespace PrimalFrontier.Game.Player;

/// <summary>Per-frame movement intent. Decouples the controller from the keyboard so tests can drive it.</summary>
public interface IPlayerInput
{
    /// <summary>x = strafe (right +), y = forward (+).</summary>
    Vector2 Move { get; }
    bool JumpHeld { get; }
    bool JumpPressed { get; }
    bool Sprint { get; }
    bool Crouch { get; }
    /// <summary>Break / attack button held.</summary>
    bool AttackHeld { get; }
    /// <summary>Place / use button held (placement repeats while held).</summary>
    bool UseHeld { get; }
    /// <summary>Pick-block pressed this frame.</summary>
    bool PickPressed { get; }
    /// <summary>Mouse-look delta in degrees since the last frame (x = yaw, y = pitch).</summary>
    Vector2 ConsumeLook();
    void EndFrame();
}

public sealed class KeyboardMouseInput : IPlayerInput
{
    private Vector2 _look;
    public bool Enabled { get; set; } = true;
    public GameSettings Settings { get; set; }

    public Vector2 Move => Enabled
        ? new Vector2(
            Input.GetActionStrength(InputSetup.MoveRight) - Input.GetActionStrength(InputSetup.MoveLeft),
            Input.GetActionStrength(InputSetup.MoveForward) - Input.GetActionStrength(InputSetup.MoveBack))
        : Vector2.Zero;

    public bool JumpHeld => Enabled && Input.IsActionPressed(InputSetup.Jump);
    public bool JumpPressed => Enabled && Input.IsActionJustPressed(InputSetup.Jump);
    /// <summary>Sprint is a toggle: tap Ctrl to switch it on or off.</summary>
    public bool Sprint => Enabled && SprintToggled;
    public bool SprintToggled { get; set; }
    private bool _toggledThisPress, _sprintHeld;
    public bool Crouch => Enabled && Input.IsActionPressed(InputSetup.Crouch);
    private bool Captured => Input.MouseMode == Input.MouseModeEnum.Captured;
    public bool AttackHeld => Enabled && Captured && Input.IsActionPressed(InputSetup.Attack);
    public bool UseHeld => Enabled && Captured && Input.IsActionPressed(InputSetup.UseItem);
    public bool PickPressed => Enabled && Captured && Input.IsActionJustPressed(InputSetup.PickBlock);

    /// <summary>Sees every input event (called from the session's _Input).</summary>
    public void HandleEvent(InputEvent e)
    {
        if (e is InputEventKey { Echo: true }) return;
        if (e.IsActionPressed(InputSetup.Sprint))
        {
            _sprintHeld = true;
            _toggledThisPress = Enabled;
            if (_toggledThisPress) SprintToggled = !SprintToggled;
        }
        else if (e.IsActionPressed(InputSetup.DropItem) && _toggledThisPress && _sprintHeld)
        {
            // Ctrl was the modifier of Ctrl+Q (drop stack), not a sprint tap: undo the toggle.
            SprintToggled = !SprintToggled;
            _toggledThisPress = false;
        }
        else if (e.IsActionReleased(InputSetup.Sprint))
        {
            _sprintHeld = false;
            _toggledThisPress = false;
        }
    }

    public void HandleMouseMotion(InputEventMouseMotion motion)
    {
        if (!Enabled || Input.MouseMode != Input.MouseModeEnum.Captured) return;
        float sens = Settings?.MouseSensitivity ?? 0.12f;
        float invert = Settings != null && Settings.InvertY ? -1f : 1f;
        _look += new Vector2(-motion.Relative.X * sens, -motion.Relative.Y * sens * invert);
    }

    public Vector2 ConsumeLook()
    {
        var l = _look;
        _look = Vector2.Zero;
        return l;
    }

    public void EndFrame()
    {
    }
}

/// <summary>Input source controlled by code (automated tests, cutscenes).</summary>
public sealed class ScriptedInput : IPlayerInput
{
    public Vector2 Move { get; set; }
    public bool JumpHeld { get; set; }
    public bool JumpPressed { get; set; }
    public bool Sprint { get; set; }
    public bool Crouch { get; set; }
    public Vector2 Look { get; set; }
    public bool AttackHeld { get; set; }
    public bool UseHeld { get; set; }
    public bool PickPressed { get; set; }

    public Vector2 ConsumeLook()
    {
        var l = Look;
        Look = Vector2.Zero;
        return l;
    }

    public void EndFrame()
    {
        JumpPressed = false;
        PickPressed = false;
    }
}
