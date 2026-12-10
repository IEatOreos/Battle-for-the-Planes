// Stand-ins for the parts of the game the main menu touches but the pictures don't need:
// the battlefield catalogue, the settings page and the app's own constants.
using System;
using UnityEngine;

namespace Planes
{
    public static class Playmats
    {
        public enum Kind { Image, Board3D }
        public class Option { public string Id = "courtyard3d", Name = "Overgrown Courtyard", Blurb = ""; public Kind Kind = Kind.Board3D; }
        static readonly Option only = new Option();
        public static Option Current { get { return only; } }
        public static Texture2D Thumbnail(Option opt) { return Resources.Load<Texture2D>("Playmats/thumbs/" + opt.Id); }
    }

    public static class SettingsView
    {
        public static void Build(RectTransform parent, Action<string, Color> toast, Action rebuild, Action chooseBattlefield, bool inGame) { }
        public static RectTransform Gallery(Transform parent, int columns, float cellW, Action onPick) { return UIKit.Rect("Gallery", parent); }
    }

    public static class PlanesApp
    {
        public const string Disclaimer = "";
    }
}
