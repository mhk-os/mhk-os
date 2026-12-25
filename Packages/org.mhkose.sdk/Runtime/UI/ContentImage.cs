using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>Shows a picture of a driver, kart, track or logo as the element's background.</summary>
    [UxmlElement]
    public partial class ContentImage : VisualElement
    {
        Texture2D image;

        [UxmlAttribute]
        public Texture2D Image
        {
            get => image;
            set
            {
                image = value;
                style.backgroundImage = value != null ? new StyleBackground(value) : new StyleBackground(StyleKeyword.Null);
            }
        }
    }
}
