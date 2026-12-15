using Godot;

namespace PrimalFrontier.Game.Core;

/// <summary>
/// Registers the default input actions in code (so they can be rebound and persisted later without
/// hand-editing project.godot). See CONTROLS.md.
/// </summary>
public static class InputSetup
{
    public const string MoveForward = "move_forward";
    public const string MoveBack = "move_back";
    public const string MoveLeft = "move_left";
    public const string MoveRight = "move_right";
    public const string Jump = "jump";
    public const string Sprint = "sprint";
    public const string Crouch = "crouch";
    public const string Inventory = "inventory";
    public const string Interact = "interact";
    public const string TogglePerspective = "toggle_perspective";
    public const string ToggleDebug = "toggle_debug";
    public const string Pause = "pause";
    public const string Attack = "attack";
    public const string UseItem = "use_item";
    public const string PickBlock = "pick_block";
    public const string HotbarNext = "hotbar_next";
    public const string HotbarPrev = "hotbar_prev";
    public const string ToggleHud = "toggle_hud";
    public const string Screenshot = "screenshot";
    public const string DropItem = "drop_item";

    public static string HotbarSlot(int i) => $"hotbar_{i}";

    public static void RegisterDefaults()
    {
        Key(MoveForward, global::Godot.Key.W);
        Key(MoveBack, global::Godot.Key.S);
        Key(MoveLeft, global::Godot.Key.A);
        Key(MoveRight, global::Godot.Key.D);
        Key(Jump, global::Godot.Key.Space);
        Key(Sprint, global::Godot.Key.Ctrl);   // toggle (see KeyboardMouseInput)
        Key(Crouch, global::Godot.Key.Shift);  // hold
        Key(Inventory, global::Godot.Key.E);
        Key(Interact, global::Godot.Key.F);
        Key(DropItem, global::Godot.Key.Q);
        Key(TogglePerspective, global::Godot.Key.V);
        Key(ToggleDebug, global::Godot.Key.F3);
        Key(ToggleHud, global::Godot.Key.F1);
        Key(Screenshot, global::Godot.Key.F2);
        Key(Pause, global::Godot.Key.Escape);
        Mouse(Attack, MouseButton.Left);
        Mouse(UseItem, MouseButton.Right);
        Mouse(PickBlock, MouseButton.Middle);
        Mouse(HotbarPrev, MouseButton.WheelUp);
        Mouse(HotbarNext, MouseButton.WheelDown);
        global::Godot.Key[] digits =
        {
            global::Godot.Key.Key1, global::Godot.Key.Key2, global::Godot.Key.Key3, global::Godot.Key.Key4, global::Godot.Key.Key5,
            global::Godot.Key.Key6, global::Godot.Key.Key7, global::Godot.Key.Key8, global::Godot.Key.Key9, global::Godot.Key.Key0,
        };
        for (int i = 0; i < 10; i++) Key(HotbarSlot(i), digits[i]);
    }

    private static void Ensure(string action)
    {
        if (!InputMap.HasAction(action)) InputMap.AddAction(action);
        else InputMap.ActionEraseEvents(action);
    }

    private static void Key(string action, global::Godot.Key key)
    {
        Ensure(action);
        InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
    }

    private static void Mouse(string action, MouseButton button)
    {
        Ensure(action);
        InputMap.ActionAddEvent(action, new InputEventMouseButton { ButtonIndex = button });
    }
}
