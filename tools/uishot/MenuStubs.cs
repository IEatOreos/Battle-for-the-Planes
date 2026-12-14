// Stand-ins for the parts of the game the main menu touches but the pictures don't need:
// the battlefield catalogue, the Ticker and Throb from Board.cs and the app's own constants.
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
        public static Option[] All { get { return new[] { only }; } }
        public static int CurrentIndex { get { return 0; } }
        public static void Select(int index) { }
        public static void Refresh() { }
        public static Texture2D Thumbnail(Option opt) { return Resources.Load<Texture2D>("Playmats/thumbs/" + opt.Id); }
    }

    /// <summary>Board.cs's per-frame callback (the deck editor and Settings use it too).</summary>
    public class Ticker : MonoBehaviour
    {
        public Action Tick;
        void Update() { if (Tick != null) Tick(); }
    }

    /// <summary>Board.cs's slow pulse of a glow; the pictures show it at full strength.</summary>
    public class Throb : MonoBehaviour { public float Low = 0.45f, Speed = 3.2f; }

    public static class PlanesApp
    {
        public const string Disclaimer = "";
    }
}
