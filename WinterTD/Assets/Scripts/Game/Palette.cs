using UnityEngine;
using WinterTD.Core;

namespace WinterTD.Game
{
    /// <summary>아트가 없을 때 쓰는 기본 색. Docs/ArtDirection 의 팔레트와 같다.</summary>
    public static class Palette
    {
        public static readonly Color Snow = Hex(0xEAF2F8);
        public static readonly Color SnowShadow = Hex(0xBFD3E6);
        public static readonly Color Path = Hex(0x8FA7BF);
        public static readonly Color Ice = Hex(0x7FD3F7);
        public static readonly Color DeepIce = Hex(0x2B6CB0);
        public static readonly Color Ember = Hex(0xFF8A3D);   // 아군 강조(따뜻한 불빛)
        public static readonly Color Wraith = Hex(0x6B5BD6);  // 적(중립) 보라
        public static readonly Color Crystal = Hex(0xB98CFF);
        public static readonly Color Gold = Hex(0xFFC845);
        public static readonly Color Danger = Hex(0xE5484D);
        public static readonly Color UiBg = new Color(0.05f, 0.09f, 0.16f, 0.82f);
        public static readonly Color UiPanel = new Color(0.10f, 0.17f, 0.28f, 0.92f);
        public static readonly Color UiText = Hex(0xF2F7FC);

        /// <summary>플레이어별 깃발 색 (최대 8)</summary>
        public static readonly Color[] Players =
        {
            Hex(0xFF8A3D), Hex(0x3DB4FF), Hex(0x5AD17A), Hex(0xF25FA8),
            Hex(0xF2D24B), Hex(0x9B7BFF), Hex(0x3FD6C6), Hex(0xC9CED6),
        };

        public static Color Tower(TowerType t)
        {
            switch (t)
            {
                case TowerType.IcicleTower: return Ice;
                case TowerType.SnowMortar: return SnowShadow;
                case TowerType.FrostSpire: return DeepIce;
                case TowerType.Barracks: return Hex(0xC0724A);
                case TowerType.SledLodge: return Hex(0xD9A066);
                case TowerType.GolemForge: return Hex(0x5F87A8);
                case TowerType.CrystalMine: return Crystal;
                default: return Color.white;
            }
        }

        public static Color Soldier(SoldierType s, int sender)
        {
            if (sender < 0) return s == SoldierType.Yeti ? Hex(0xDCE6F0) : Wraith;
            return Players[sender % Players.Length];
        }

        public static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);
    }
}
