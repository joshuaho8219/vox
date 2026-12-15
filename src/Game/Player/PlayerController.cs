using System;
using Godot;
using PrimalFrontier.Game.Core;
using PrimalFrontier.Voxel.Blocks;
using PrimalFrontier.Voxel.Physics;
using PrimalFrontier.Voxel.World;
using NVec3 = System.Numerics.Vector3;
using Aabb = PrimalFrontier.Voxel.Physics.Aabb;

namespace PrimalFrontier.Game.Player;

public enum CameraMode
{
    FirstPerson = 0,
    ThirdPersonBack = 1,
    ThirdPersonFront = 2,
}

/// <summary>
/// First/third-person character controller using voxel AABB collision (no physics bodies).
/// Features: acceleration/deceleration, sprinting, crouching with edge protection, coyote time,
/// jump buffering, swimming, view bobbing and FOV kick.
/// </summary>
public partial class PlayerController : Node3D
{
    // Tunables (metres, seconds).
    public const float Width = 0.6f;
    public const float StandHeight = 1.8f;
    public const float CrouchHeight = 1.5f;
    public const float StandEye = 1.62f;
    public const float CrouchEye = 1.27f;
    public const float WalkSpeed = 4.3f;
    public const float SprintSpeed = 6.8f;
    public const float CrouchSpeed = 1.7f;
    public const float SwimSpeed = 3.0f;
    public const float Gravity = 28f;
    public const float JumpHeight = 1.25f;
    public const float TerminalVelocity = 56f;
    public const float CoyoteTime = 0.12f;
    public const float JumpBufferTime = 0.15f;
    public const float FlySpeed = 10.9f;
    public const float FlySprintSpeed = 21.6f;
    public const float FlyVerticalSpeed = 7.5f;
    public const float DoubleTapWindow = 0.3f;

    public IPlayerInput InputSource { get; set; }
    public GameSettings Settings { get; set; }

    public NVec3 Feet { get; private set; }
    public NVec3 Velocity { get; private set; }
    public float Yaw { get; set; }   // degrees, 0 = looking toward -Z
    public float Pitch { get; set; } // degrees, + = up
    public bool OnGround { get; private set; }
    public bool Crouching { get; private set; }
    public bool Sprinting { get; private set; }
    public bool InWater { get; private set; }
    public bool HeadInWater { get; private set; }
    public bool Frozen { get; private set; } = true;
    public CameraMode CameraMode { get; private set; } = CameraMode.FirstPerson;
    public float DistanceTravelled { get; private set; }
    public float LastLandingSpeed { get; private set; }

    /// <summary>Creative: double-tapping jump toggles flight.</summary>
    public bool CanFly
    {
        get => _canFly;
        set
        {
            _canFly = value;
            if (!value) Flying = false;
        }
    }

    public bool Flying { get; set; }
    private bool _canFly;
    private double _clock;
    private double _lastJumpTap = -10;

    public Camera3D Camera => _camera;
    public NVec3 EyePosition => Feet + new NVec3(0, _eyeHeight, 0);

    private VoxelWorldData _world;
    private VoxelPhysics _physics;
    private BlockRegistry _registry;
    private Node3D _head;
    private Camera3D _camera;
    private PlayerAvatar _avatar;
    private float _eyeHeight = StandEye;
    private float _coyote;
    private float _jumpBuffer;
    private float _bobPhase;
    private float _bobAmount;
    private float _fovKick;
    private float _thirdPersonDistance = 4f;

    public void Init(VoxelWorldData world, BlockRegistry registry, GameSettings settings, IPlayerInput input)
    {
        _world = world;
        _registry = registry;
        _physics = new VoxelPhysics(world, registry);
        Settings = settings;
        InputSource = input;
    }

    public override void _Ready()
    {
        _head = new Node3D { Name = "Head" };
        AddChild(_head);
        _camera = new Camera3D { Name = "Camera", Current = true, Near = 0.05f, Far = 2000f };
        _head.AddChild(_camera);
        _avatar = new PlayerAvatar { Name = "Avatar" };
        AddChild(_avatar);
        _avatar.SetShadowOnly(true);
        ApplyCameraSettings();
    }

    public void ApplyCameraSettings()
    {
        if (_camera == null || Settings == null) return;
        _camera.Fov = Settings.FieldOfView;
        _camera.Far = Math.Max(600f, Settings.RenderDistance * 32f + 200f);
    }

    public void Teleport(NVec3 feet, float? yaw = null, float? pitch = null)
    {
        Feet = feet;
        Velocity = NVec3.Zero;
        if (yaw.HasValue) Yaw = yaw.Value;
        if (pitch.HasValue) Pitch = pitch.Value;
        UpdateTransforms(0);
    }

    public void CyclePerspective()
    {
        CameraMode = (CameraMode)(((int)CameraMode + 1) % 3);
        _avatar.SetShadowOnly(CameraMode == CameraMode.FirstPerson);
    }

    private Aabb Box => Aabb.FromFeet(Feet, Width, Crouching ? CrouchHeight : StandHeight);

    /// <summary>The player only simulates when the terrain around them exists, so they can never fall through unloaded chunks.</summary>
    private bool SurroundingsLoaded()
    {
        int x = (int)MathF.Floor(Feet.X), z = (int)MathF.Floor(Feet.Z);
        return _physics.IsLoaded(x - 2, z - 2) && _physics.IsLoaded(x + 2, z - 2) &&
               _physics.IsLoaded(x - 2, z + 2) && _physics.IsLoaded(x + 2, z + 2);
    }

    public override void _Process(double delta)
    {
        if (_physics == null || InputSource == null) return;
        float dt = Math.Min((float)delta, 0.1f);
        _clock += dt;

        var look = InputSource.ConsumeLook();
        Yaw = Mathf.Wrap(Yaw + look.X, -180f, 180f);
        Pitch = Mathf.Clamp(Pitch + look.Y, -89f, 89f);

        Frozen = !SurroundingsLoaded();
        if (!Frozen)
        {
            int steps = Math.Max(1, (int)MathF.Ceiling(dt / (1f / 120f)));
            float h = dt / steps;
            for (int i = 0; i < steps; i++) Step(h, i == 0);
        }
        else
        {
            Velocity = NVec3.Zero;
        }
        InputSource.EndFrame();
        UpdateTransforms(dt);
    }

    private bool IsLiquidAt(float x, float y, float z)
    {
        if (!_world.TryGetBlock((int)MathF.Floor(x), (int)MathF.Floor(y), (int)MathF.Floor(z), out ushort id)) return false;
        return _registry.RenderOf[id] == BlockRenderType.Liquid;
    }

    private void Step(float h, bool firstSubstep)
    {
        var input = InputSource;
        var move = input.Move;
        if (move.LengthSquared() > 1f) move = move.Normalized();

        if (firstSubstep && input.JumpPressed && CanFly)
        {
            if (_clock - _lastJumpTap < DoubleTapWindow)
            {
                Flying = !Flying;
                _lastJumpTap = -10;
                Velocity = new NVec3(Velocity.X, 0, Velocity.Z);
            }
            else _lastJumpTap = _clock;
        }
        if (Flying)
        {
            FlyStep(h, move);
            return;
        }

        // Crouch: entering is immediate, standing up requires headroom.
        if (input.Crouch) Crouching = true;
        else if (Crouching && !_physics.Overlaps(Aabb.FromFeet(Feet, Width, StandHeight))) Crouching = false;

        InWater = IsLiquidAt(Feet.X, Feet.Y + 0.4f, Feet.Z);
        HeadInWater = IsLiquidAt(Feet.X, Feet.Y + _eyeHeight, Feet.Z);
        Sprinting = input.Sprint && move.Y > 0.1f && !Crouching && (OnGround || Sprinting || InWater);
        if (move.Y <= 0.1f) Sprinting = false;

        float yawRad = Mathf.DegToRad(Yaw);
        var forward = new NVec3(-MathF.Sin(yawRad), 0, -MathF.Cos(yawRad));
        var right = new NVec3(MathF.Cos(yawRad), 0, -MathF.Sin(yawRad));
        var wish = forward * move.Y + right * move.X;

        float speed = Crouching ? CrouchSpeed : Sprinting ? SprintSpeed : WalkSpeed;
        var v = Velocity;

        if (firstSubstep && input.JumpPressed) _jumpBuffer = JumpBufferTime;
        else _jumpBuffer -= h;

        if (InWater)
        {
            speed = Sprinting ? SwimSpeed * 1.5f : SwimSpeed;
            v.Y -= 7f * h;
            if (input.JumpHeld) v.Y += 18f * h;
            v.Y = Math.Clamp(v.Y, -4f, 3.6f);
            v *= 1f - Math.Min(1f, 2.2f * h);
            var target = wish * speed;
            v.X = MoveToward(v.X, target.X, 20f * h);
            v.Z = MoveToward(v.Z, target.Z, 20f * h);
        }
        else
        {
            if (OnGround) _coyote = CoyoteTime;
            else _coyote -= h;

            if ((_jumpBuffer > 0f || (input.JumpHeld && OnGround)) && _coyote > 0f)
            {
                v.Y = MathF.Sqrt(2f * Gravity * JumpHeight);
                if (Sprinting) v += forward * 1.2f; // sprint-jump boost
                _coyote = 0f;
                _jumpBuffer = 0f;
                OnGround = false;
            }

            v.Y = Math.Max(v.Y - Gravity * h, -TerminalVelocity);
            var targetH = wish * speed;
            bool hasInput = wish.LengthSquared() > 0.001f;
            float accel = OnGround ? (hasInput ? 55f : 42f) : (hasInput ? 16f : 2.5f);
            var hv = new Vector2(v.X, v.Z);
            hv = hv.MoveToward(new Vector2(targetH.X, targetH.Z), accel * h);
            v.X = hv.X;
            v.Z = hv.Y;
        }

        var motion = v * h;
        if (Crouching && OnGround && !InWater) motion = ApplyEdgeGuard(motion);

        var box = Box;
        var applied = _physics.Move(ref box, motion, out var flags);
        Feet = new NVec3((box.Min.X + box.Max.X) * 0.5f, box.Min.Y, (box.Min.Z + box.Max.Z) * 0.5f);

        bool wasGround = OnGround;
        if ((flags & CollisionFlags.X) != 0) v.X = 0;
        if ((flags & CollisionFlags.Z) != 0) v.Z = 0;
        if ((flags & CollisionFlags.Ground) != 0)
        {
            if (!wasGround) LastLandingSpeed = -v.Y;
            OnGround = true;
            v.Y = 0;
        }
        else
        {
            OnGround = false;
            if ((flags & CollisionFlags.Ceiling) != 0) v.Y = 0;
        }

        // Climb out of water onto a ledge.
        if (InWater && input.JumpHeld && (flags & (CollisionFlags.X | CollisionFlags.Z)) != 0) v.Y = 5.5f;

        Velocity = v;
        DistanceTravelled += new Vector2(applied.X, applied.Z).Length();
    }

    private void FlyStep(float h, Vector2 move)
    {
        var input = InputSource;
        Crouching = false;
        InWater = IsLiquidAt(Feet.X, Feet.Y + 0.4f, Feet.Z);
        HeadInWater = IsLiquidAt(Feet.X, Feet.Y + _eyeHeight, Feet.Z);
        Sprinting = input.Sprint && move.Y > 0.1f;
        float yawRad = Mathf.DegToRad(Yaw);
        var forward = new NVec3(-MathF.Sin(yawRad), 0, -MathF.Cos(yawRad));
        var right = new NVec3(MathF.Cos(yawRad), 0, -MathF.Sin(yawRad));
        var target = (forward * move.Y + right * move.X) * (Sprinting ? FlySprintSpeed : FlySpeed);
        target.Y = (input.JumpHeld ? FlyVerticalSpeed : 0f) - (input.Crouch ? FlyVerticalSpeed : 0f);
        var v = Velocity;
        float accel = 40f * h;
        v.X = MoveToward(v.X, target.X, accel);
        v.Y = MoveToward(v.Y, target.Y, accel);
        v.Z = MoveToward(v.Z, target.Z, accel);

        var box = Box;
        var applied = _physics.Move(ref box, v * h, out var flags);
        Feet = new NVec3((box.Min.X + box.Max.X) * 0.5f, box.Min.Y, (box.Min.Z + box.Max.Z) * 0.5f);
        if ((flags & CollisionFlags.X) != 0) v.X = 0;
        if ((flags & CollisionFlags.Z) != 0) v.Z = 0;
        if ((flags & CollisionFlags.Ceiling) != 0) v.Y = 0;
        OnGround = (flags & CollisionFlags.Ground) != 0;
        if (OnGround)
        {
            Flying = false; // touching down ends flight
            v.Y = 0;
        }
        Velocity = v;
        DistanceTravelled += new Vector2(applied.X, applied.Z).Length();
    }

    /// <summary>Stops a crouching player from walking off an edge (one axis at a time, like sneaking).</summary>
    private NVec3 ApplyEdgeGuard(NVec3 motion)
    {
        const float probe = 0.6f;
        const float step = 0.05f;
        var box = Box;
        float dx = motion.X, dz = motion.Z;
        while (dx != 0 && !_physics.Overlaps(box.Offset(new NVec3(dx, -probe, 0))))
            dx = MathF.Abs(dx) < step ? 0 : dx - MathF.Sign(dx) * step;
        while (dz != 0 && !_physics.Overlaps(box.Offset(new NVec3(0, -probe, dz))))
            dz = MathF.Abs(dz) < step ? 0 : dz - MathF.Sign(dz) * step;
        while (dx != 0 && dz != 0 && !_physics.Overlaps(box.Offset(new NVec3(dx, -probe, dz))))
        {
            dx = MathF.Abs(dx) < step ? 0 : dx - MathF.Sign(dx) * step;
            dz = MathF.Abs(dz) < step ? 0 : dz - MathF.Sign(dz) * step;
        }
        return new NVec3(dx, motion.Y, dz);
    }

    private static float MoveToward(float from, float to, float delta) =>
        MathF.Abs(to - from) <= delta ? to : from + MathF.Sign(to - from) * delta;

    private void UpdateTransforms(float dt)
    {
        if (_head == null) return;
        Position = new Vector3(Feet.X, Feet.Y, Feet.Z);
        float targetEye = Crouching ? CrouchEye : StandEye;
        _eyeHeight = dt > 0 ? Mathf.Lerp(_eyeHeight, targetEye, 1f - MathF.Exp(-14f * dt)) : targetEye;
        _head.Position = new Vector3(0, _eyeHeight, 0);
        _head.Rotation = new Vector3(Mathf.DegToRad(Pitch), Mathf.DegToRad(Yaw), 0);
        _avatar.Rotation = new Vector3(0, Mathf.DegToRad(Yaw), 0);

        float hSpeed = new Vector2(Velocity.X, Velocity.Z).Length();
        _avatar.Animate(dt, hSpeed, OnGround, Crouching, Mathf.DegToRad(Pitch));

        // View bobbing (first person only).
        bool bob = Settings?.ViewBobbing ?? true;
        float bobTarget = bob && OnGround && hSpeed > 0.5f && CameraMode == CameraMode.FirstPerson ? Math.Min(hSpeed / SprintSpeed, 1f) : 0f;
        _bobAmount = Mathf.Lerp(_bobAmount, bobTarget, 1f - MathF.Exp(-8f * Math.Max(dt, 0.0001f)));
        _bobPhase += dt * (5.5f + hSpeed * 1.1f);
        var bobOffset = new Vector3(MathF.Sin(_bobPhase) * 0.035f, MathF.Abs(MathF.Cos(_bobPhase)) * 0.05f - 0.025f, 0) * _bobAmount;

        // FOV kick when sprinting.
        float kickTarget = Sprinting && hSpeed > WalkSpeed + 0.5f ? 8f : 0f;
        _fovKick = Mathf.Lerp(_fovKick, kickTarget, 1f - MathF.Exp(-6f * Math.Max(dt, 0.0001f)));
        _camera.Fov = (Settings?.FieldOfView ?? 75f) + _fovKick;

        switch (CameraMode)
        {
            case CameraMode.FirstPerson:
                _camera.Position = bobOffset;
                _camera.Rotation = Vector3.Zero;
                _avatar.Visible = true;
                break;
            case CameraMode.ThirdPersonBack:
            case CameraMode.ThirdPersonFront:
            {
                bool front = CameraMode == CameraMode.ThirdPersonFront;
                var camBack = _head.GlobalTransform.Basis.Z * (front ? -1f : 1f);
                var eye = EyePosition;
                float wanted = 4f;
                var dir = new NVec3(camBack.X, camBack.Y, camBack.Z);
                if (VoxelRaycast.Cast(_world, eye, dir, wanted + 0.3f, id => _registry.OpaqueOf[id], out var hit))
                    wanted = Math.Max(0.6f, hit.Distance - 0.3f);
                _thirdPersonDistance = Mathf.Lerp(_thirdPersonDistance, wanted, 1f - MathF.Exp(-20f * Math.Max(dt, 0.0001f)));
                _camera.Position = new Vector3(0, 0, front ? -_thirdPersonDistance : _thirdPersonDistance);
                _camera.Rotation = front ? new Vector3(0, Mathf.Pi, 0) : Vector3.Zero;
                break;
            }
        }
    }
}
