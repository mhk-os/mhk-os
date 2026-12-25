using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>Fades a picture element through a list of pictures.</summary>
    public sealed class ImageCycle
    {
        /// <summary>USS class of the fade layer. Its opacity transition in MHKMenu.uss is the fade.</summary>
        public const string LayerClass = "image-fade";
        const string ShownClass = "shown";

        readonly VisualElement host, layer;
        IReadOnlyList<Texture2D> pictures = Array.Empty<Texture2D>();
        bool layerShown;

        public ImageCycle(VisualElement host)
        {
            this.host = host;
            layer = new VisualElement { pickingMode = PickingMode.Ignore };
            layer.AddToClassList(LayerClass);
            host.Add(layer);
        }

        public int Index { get; private set; }

        /// <summary>Shows the picture at <paramref name="start"/> without a fade.</summary>
        public void Show(IReadOnlyList<Texture2D> list, int start = 0)
        {
            pictures = list;
            Index = list.Count > 0 ? Mathf.Abs(start) % list.Count : 0;
            var picture = list.Count > 0 ? list[Index] : null;
            host.SetImage(picture);
            layer.SetImage(picture);
            layerShown = false;
            layer.RemoveFromClassList(ShownClass);
        }

        /// <summary>Fades to the next picture. Does nothing with fewer than two.</summary>
        public void Step()
        {
            if (pictures.Count < 2) return;
            Index = (Index + 1) % pictures.Count;
            layerShown = !layerShown;
            (layerShown ? layer : host).SetImage(pictures[Index]);
            layer.EnableInClassList(ShownClass, layerShown);
        }
    }
}
