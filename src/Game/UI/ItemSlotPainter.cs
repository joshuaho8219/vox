using System;
using Godot;
using PrimalFrontier.Game.Rendering;
using PrimalFrontier.Voxel.Items;

namespace PrimalFrontier.Game.UI;

/// <summary>Draws item slots (background, icon, stack count, durability bar) for any Control.</summary>
public static class ItemSlotPainter
{
    public static readonly Color SlotFill = new(0.16f, 0.17f, 0.15f, 0.78f);
    public static readonly Color SlotBorder = new(0.4f, 0.42f, 0.36f, 0.85f);
    public static readonly Color Hover = new(1f, 1f, 1f, 0.16f);

    public static void DrawSlot(CanvasItem ci, Rect2 rect, bool hovered = false)
    {
        ci.DrawRect(rect, SlotFill);
        ci.DrawRect(rect, SlotBorder, false, 1.5f);
        if (hovered) ci.DrawRect(rect, Hover);
    }

    public static void DrawStack(CanvasItem ci, Rect2 rect, ItemStack stack, BlockArt art, ItemRegistry items, bool showCount = true, float alpha = 1f)
    {
        if (stack.IsEmpty) return;
        var icon = art.ItemIcon(stack.Item);
        var modulate = new Color(1, 1, 1, alpha);
        if (icon != null) ci.DrawTextureRect(icon, rect.Grow(-rect.Size.X * 0.12f), false, modulate);
        var def = items[stack.Item];
        if (def.HasDurability && stack.Damage > 0)
        {
            float frac = 1f - stack.Damage / (float)def.Durability;
            var bar = new Rect2(rect.Position.X + 5, rect.End.Y - 7, rect.Size.X - 10, 3);
            ci.DrawRect(bar.Grow(1), new Color(0, 0, 0, 0.85f * alpha));
            var color = Color.FromHsv(0.33f * frac, 0.85f, 0.95f, alpha);
            ci.DrawRect(new Rect2(bar.Position, new Vector2(bar.Size.X * frac, bar.Size.Y)), color);
        }
        if (showCount && stack.Count > 1)
        {
            var font = ThemeDB.FallbackFont;
            int size = Math.Max(11, (int)(rect.Size.X * 0.3f));
            string text = stack.Count.ToString();
            var pos = rect.End - new Vector2(4 + font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X, 5);
            ci.DrawString(font, pos + new Vector2(1, 1), text, HorizontalAlignment.Left, -1, size, new Color(0, 0, 0, 0.9f * alpha));
            ci.DrawString(font, pos, text, HorizontalAlignment.Left, -1, size, new Color(1, 1, 1, alpha));
        }
    }

    /// <summary>Tooltip lines for an item stack.</summary>
    public static string Describe(ItemStack stack, ItemRegistry items, PrimalFrontier.Voxel.Blocks.BlockRegistry blocks, SmeltingRegistry smelting = null)
    {
        var def = items[stack.Item];
        var sb = new System.Text.StringBuilder(def.DisplayName);
        if (def.IsTool)
        {
            sb.Append($"\n{char.ToUpperInvariant(def.ToolType[0])}{def.ToolType[1..]} · tier {def.ToolTier} · speed ×{def.MiningSpeed:0.#}");
            if (def.HasDurability) sb.Append($"\nDurability {def.Durability - stack.Damage} / {def.Durability}");
        }
        else if (def.IsBlock)
        {
            var b = blocks[def.Block];
            if (b.Hardness >= 0 && b.HarvestTier > 0) sb.Append($"\nNeeds a tier {b.HarvestTier} {b.HarvestTool} to collect");
            else if (b.HarvestTool.Length > 0) sb.Append($"\nBest broken with a {b.HarvestTool}");
            if (b.IsStation) sb.Append("\nRight-click to use (crouch to place against it)");
            if (b.LightEmission > 0) sb.Append($"\nGives light ({b.LightEmission})");
        }
        if (def.IsArmor)
        {
            sb.Append($"\nArmour · {def.ArmorSlot} · defense {def.Defense:0.#}");
            if (def.HasDurability) sb.Append($"\nDurability {def.Durability - stack.Damage} / {def.Durability}");
        }
        if (smelting != null)
        {
            var recipe = smelting.Find(stack);
            if (recipe != null) sb.Append($"\nSmelts into {items[recipe.Result.Item].DisplayName} ({recipe.Seconds:0.#} s)");
            float fuel = smelting.FuelSeconds(stack);
            if (fuel > 0) sb.Append($"\nFuel: burns {fuel:0.#} s");
        }
        return sb.ToString();
    }
}
