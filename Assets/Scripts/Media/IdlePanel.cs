using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace RtspSubsystem
{
    /// <summary>
    /// 静态 Idle 页面：UGUI Image 显示 Texture/UI界面.png（等比铺满不变形）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class IdlePanel : MonoBehaviour
    {
        private Image _image;
        private Texture2D _texture;

        public void Build(RectTransform parent, string imagePath)
        {
            var rt = UiFactory.NewRect("IdlePanel", parent);
            UiFactory.Stretch(rt);
            // 单个 Image 同时承载背景色和静态贴图（一个 GameObject 只能有一个 Image）
            _image = UiFactory.AddImage(rt, new Color32(11, 14, 18, 255));
            _image.preserveAspect = true;
            _image.raycastTarget = false;

            if (string.IsNullOrEmpty(imagePath) || !File.Exists(imagePath))
            {
                Debug.LogWarning($"[Idle] 未找到静态图: {imagePath}");
                return;
            }

            var data = File.ReadAllBytes(imagePath);
            _texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (_texture.LoadImage(data))
            {
                _image.sprite = Sprite.Create(_texture, new Rect(0, 0, _texture.width, _texture.height), new Vector2(0.5f, 0.5f));
                Debug.Log($"[Idle] 静态图加载成功 {_texture.width}×{_texture.height}");
            }
        }

        private void OnDestroy()
        {
            if (_image != null && _image.sprite != null) Destroy(_image.sprite);
            if (_texture != null) Destroy(_texture);
        }
    }
}
