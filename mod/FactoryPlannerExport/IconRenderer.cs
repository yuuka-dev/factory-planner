using System;
using System.Runtime.CompilerServices;
using Mafi;
using Mafi.Unity;
using UnityEngine;
using YuukaDev.FactoryPlanner.Export;

namespace YuukaDev.FactoryPlanner.ExportMod;

/// <summary>
/// ゲームの中の絵を，PNG のバイト列にする．メインスレッドから呼ぶ．
/// 使うのは，本体の絵の置き場（<see cref="AssetsDb"/>）の公開の入口と，Unity の公開の機能だけ．
/// </summary>
internal sealed class IconRenderer
{
    private readonly AssetsDb _assets;

    private IconRenderer(AssetsDb assets) => _assets = assets;

    /// <summary>用意できなければ null（アイコンなしで続ける）．</summary>
    public static IconRenderer? TryCreate(DependencyResolver resolver)
    {
        try
        {
            return Create(resolver);
        }
        catch (Exception ex)
        {
            Log.Exception(ex, "FactoryPlannerExport: アイコンを書き出す用意ができませんでした．アイコンなしで続けます．");
            return null;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static IconRenderer Create(DependencyResolver resolver) => new IconRenderer(resolver.Resolve<AssetsDb>());

    /// <summary>
    /// 長辺を <see cref="ExportPumpOptions.DefaultIconMaxSide"/> までに縮めた PNG．絵が無ければ null．
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public byte[]? Render(string sourcePath)
    {
        if (_assets.TryGetSharedAsset<Texture2D>(sourcePath, out Texture2D texture, suppressErrors: true, doNotCache: false) && texture != null)
        {
            return Encode(texture, new Rect(0f, 0f, texture.width, texture.height));
        }

        // 絵がスプライトとして置いてある場合．スプライトが使っている範囲だけを取り出す
        if (_assets.TryGetSharedAsset<Sprite>(sourcePath, out Sprite sprite, suppressErrors: true, doNotCache: false)
            && sprite != null && sprite.texture != null)
        {
            return Encode(sprite.texture, sprite.textureRect);
        }

        return null;
    }

    // 元の絵は読み出せない設定のことがあるので，描き先へ写してから読み戻す．元の絵は共有のものなので，変えない
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static byte[]? Encode(Texture2D source, Rect region)
    {
        if (source.width <= 0 || source.height <= 0 || region.width < 1f || region.height < 1f)
        {
            return null;
        }

        int maxSide = ExportPumpOptions.DefaultIconMaxSide;
        float longSide = Math.Max(region.width, region.height);
        float scale = longSide > maxSide ? maxSide / longSide : 1f;
        int width = Math.Max(1, (int)Math.Round(region.width * scale));
        int height = Math.Max(1, (int)Math.Round(region.height * scale));

        RenderTexture target = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
        RenderTexture previous = RenderTexture.active;
        Texture2D? copy = null;
        try
        {
            var uvScale = new Vector2(region.width / source.width, region.height / source.height);
            var uvOffset = new Vector2(region.x / source.width, region.y / source.height);
            Graphics.Blit(source, target, uvScale, uvOffset);
            RenderTexture.active = target;
            copy = new Texture2D(width, height, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
            copy.Apply();
            return ImageConversion.EncodeToPNG(copy);
        }
        finally
        {
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            if (copy != null)
            {
                UnityEngine.Object.Destroy(copy);
            }
        }
    }
}
