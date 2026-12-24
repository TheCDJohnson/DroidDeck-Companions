// Compile-time stand-ins for the few Unity members VampDeck calls. Only names and signatures matter: at run time the
// real UnityEngine.CoreModule that BepInEx generates from the game is used. This assembly is never shipped.
using System;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace UnityEngine
{
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } }
    public struct Color32 { public byte r, g, b, a; }
    public struct Rect
    {
        public Rect(float x, float y, float width, float height) { }
        public float x { get => 0; set { } }
        public float y { get => 0; set { } }
        public float width { get => 0; set { } }
        public float height { get => 0; set { } }
    }
    public enum TextureFormat { RGBA32 = 4 }

    public class Object : Il2CppObjectBase
    {
        public Object(IntPtr p) : base(p) { }
        public static void Destroy(Object obj) { }
        public static implicit operator bool(Object exists) => false;
    }
    public class Component : Object { public Component(IntPtr p) : base(p) { } }
    public class Behaviour : Component { public Behaviour(IntPtr p) : base(p) { } }
    public class MonoBehaviour : Behaviour { public MonoBehaviour(IntPtr p) : base(p) { } }
    public class Texture : Object
    {
        public Texture(IntPtr p) : base(p) { }
        public virtual int width { get => 0; set { } }
        public virtual int height { get => 0; set { } }
    }
    public class Texture2D : Texture
    {
        public Texture2D(IntPtr p) : base(p) { }
        public Texture2D(int width, int height, TextureFormat textureFormat, bool mipChain) : base(IntPtr.Zero) { }
        public void ReadPixels(Rect source, int destX, int destY) { }
        public Il2CppStructArray<Color32> GetPixels32() => null;
    }
    public class RenderTexture : Texture
    {
        public RenderTexture(IntPtr p) : base(p) { }
        public static RenderTexture active { get => null; set { } }
        public static RenderTexture GetTemporary(int width, int height, int depthBuffer) => null;
        public static void ReleaseTemporary(RenderTexture temp) { }
    }
    public class Sprite : Object
    {
        public Sprite(IntPtr p) : base(p) { }
        public Rect rect => default;
        public Rect textureRect => default;
        public Texture2D texture => null;
    }
    public class Graphics : Il2CppObjectBase
    {
        public Graphics(IntPtr p) : base(p) { }
        public static void Blit(Texture source, RenderTexture dest, Vector2 scale, Vector2 offset) { }
    }
}
