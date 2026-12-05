using System;
using System.IO;
using UnityEngine;
namespace ValheimNpcCompanions
{
    internal static class BellIcon
    {
        internal const string Resource = "ValheimNpcCompanions.BellIcon.png";
        private static Sprite icon;
        internal static Sprite Load()
        {
            if (icon) return icon;
            using (var source = typeof(BellIcon).Assembly.GetManifestResourceStream(Resource)) {
                if (source == null) throw new InvalidOperationException("Embedded alarm bell icon is missing.");
                using (var buffer = new MemoryStream()) {
                    source.CopyTo(buffer);
                    var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    texture.name = "Quartermaster bell icon"; texture.wrapMode = TextureWrapMode.Clamp; texture.filterMode = FilterMode.Bilinear;
                    if (!ImageConversion.LoadImage(texture, buffer.ToArray(), true)) {
                        UnityEngine.Object.Destroy(texture); throw new InvalidOperationException("Alarm bell icon could not be decoded.");
                    }
                    icon = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f), 100f);
                    icon.name = "Settlement alarm bell";
                    return icon;
                }
            }
        }
    }
}
