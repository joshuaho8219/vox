using Godot;

namespace PrimalFrontier.Game.Player;

/// <summary>
/// Low-poly blocky survivor model with procedural limb animation. Visible in third person; in first
/// person it only casts a shadow so the player still sees their silhouette on the ground.
/// </summary>
public partial class PlayerAvatar : Node3D
{
    private Node3D _head, _armL, _armR, _legL, _legR, _body;
    private float _phase;
    private float _swing;

    public override void _Ready()
    {
        var skin = Mat(new Color(0.78f, 0.6f, 0.47f));
        var tunic = Mat(new Color(0.36f, 0.42f, 0.27f));
        var belt = Mat(new Color(0.3f, 0.2f, 0.12f));
        var trousers = Mat(new Color(0.33f, 0.27f, 0.21f));
        var boots = Mat(new Color(0.2f, 0.15f, 0.11f));
        var hair = Mat(new Color(0.22f, 0.15f, 0.1f));

        _body = new Node3D { Name = "Body", Position = new Vector3(0, 0.75f, 0) };
        AddChild(_body);
        Box(_body, new Vector3(0.5f, 0.68f, 0.28f), new Vector3(0, 0.36f, 0), tunic);
        Box(_body, new Vector3(0.52f, 0.08f, 0.3f), new Vector3(0, 0.04f, 0), belt);

        _head = Pivot(_body, new Vector3(0, 0.72f, 0));
        Box(_head, new Vector3(0.4f, 0.4f, 0.4f), new Vector3(0, 0.2f, 0), skin);
        Box(_head, new Vector3(0.42f, 0.12f, 0.42f), new Vector3(0, 0.38f, 0.0f), hair);
        Box(_head, new Vector3(0.42f, 0.28f, 0.08f), new Vector3(0, 0.24f, 0.18f), hair);
        // Eyes so the facing direction is readable.
        Box(_head, new Vector3(0.06f, 0.05f, 0.02f), new Vector3(-0.09f, 0.22f, -0.205f), Mat(new Color(0.1f, 0.1f, 0.12f)));
        Box(_head, new Vector3(0.06f, 0.05f, 0.02f), new Vector3(0.09f, 0.22f, -0.205f), Mat(new Color(0.1f, 0.1f, 0.12f)));

        _armL = Pivot(_body, new Vector3(-0.34f, 0.66f, 0));
        Box(_armL, new Vector3(0.18f, 0.66f, 0.2f), new Vector3(0, -0.3f, 0), tunic);
        Box(_armL, new Vector3(0.16f, 0.12f, 0.18f), new Vector3(0, -0.66f, 0), skin);
        _armR = Pivot(_body, new Vector3(0.34f, 0.66f, 0));
        Box(_armR, new Vector3(0.18f, 0.66f, 0.2f), new Vector3(0, -0.3f, 0), tunic);
        Box(_armR, new Vector3(0.16f, 0.12f, 0.18f), new Vector3(0, -0.66f, 0), skin);

        _legL = Pivot(this, new Vector3(-0.13f, 0.75f, 0));
        Box(_legL, new Vector3(0.22f, 0.62f, 0.24f), new Vector3(0, -0.31f, 0), trousers);
        Box(_legL, new Vector3(0.24f, 0.14f, 0.28f), new Vector3(0, -0.68f, -0.02f), boots);
        _legR = Pivot(this, new Vector3(0.13f, 0.75f, 0));
        Box(_legR, new Vector3(0.22f, 0.62f, 0.24f), new Vector3(0, -0.31f, 0), trousers);
        Box(_legR, new Vector3(0.24f, 0.14f, 0.28f), new Vector3(0, -0.68f, -0.02f), boots);
    }

    private static StandardMaterial3D Mat(Color c) => new()
    {
        AlbedoColor = c,
        Roughness = 0.9f,
    };

    private static Node3D Pivot(Node3D parent, Vector3 pos)
    {
        var n = new Node3D { Position = pos };
        parent.AddChild(n);
        return n;
    }

    private static void Box(Node3D parent, Vector3 size, Vector3 pos, Material mat)
    {
        parent.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size, Material = mat },
            Position = pos,
        });
    }

    public void SetShadowOnly(bool shadowOnly)
    {
        SetCastMode(this, shadowOnly ? GeometryInstance3D.ShadowCastingSetting.ShadowsOnly : GeometryInstance3D.ShadowCastingSetting.On);
    }

    private static void SetCastMode(Node n, GeometryInstance3D.ShadowCastingSetting mode)
    {
        if (n is GeometryInstance3D g) g.CastShadow = mode;
        foreach (var c in n.GetChildren()) SetCastMode(c, mode);
    }

    /// <summary>Animates limbs from horizontal speed; pitch is the camera pitch in radians.</summary>
    public void Animate(float delta, float horizontalSpeed, bool onGround, bool crouching, float pitch)
    {
        float target = onGround ? Mathf.Clamp(horizontalSpeed / 6.5f, 0f, 1f) : 0.25f;
        _swing = Mathf.Lerp(_swing, target, 1f - Mathf.Exp(-10f * delta));
        _phase += delta * (4f + horizontalSpeed * 1.4f);
        float s = Mathf.Sin(_phase) * 0.9f * _swing;
        _legL.Rotation = new Vector3(s, 0, 0);
        _legR.Rotation = new Vector3(-s, 0, 0);
        _armL.Rotation = new Vector3(-s * 0.8f, 0, 0.05f);
        _armR.Rotation = new Vector3(s * 0.8f, 0, -0.05f);
        _body.Rotation = new Vector3(crouching ? -0.45f : 0f, 0, 0);
        _body.Position = new Vector3(0, crouching ? 0.6f : 0.75f, crouching ? 0.12f : 0f);
        _head.Rotation = new Vector3(Mathf.Clamp(pitch, -1.2f, 1.2f) + (crouching ? 0.45f : 0f), 0, 0);
    }
}
