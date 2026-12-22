using System.Collections.Generic;
using MHK.Karts;
using MHK.Modding;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    public partial class RaceHud
    {
        void OnPowerupHit(Kart other, PowerupDefinition item, bool incoming)
        {
            if (resultsShown || hud.panel == null) return;
            var character = other.Character;
            var icon = character != null ? character.Portrait : null;
            var notice = incoming ? hitsTaken : hitsDealt;
            notice.Show(icon, item.Icon != null ? item.Icon : unknownItemIcon, other.DisplayName);
        }

        // A blast can catch several opponents in one tick. Give each a turn without delaying hits in the other direction.
        sealed class HitNotice
        {
            const float Duration = 2.5f, BurstDuration = 0.8f;
            readonly VisualElement plate, driver, item;
            readonly Label name;
            Queue<(Texture2D driver, Texture2D item, string name)> pending;
            float left;

            public HitNotice(VisualElement slot)
            {
                plate = slot.Q(className: "hud-hit");
                driver = plate.Q(className: "hud-hit-driver");
                item = plate.Q(className: "hud-hit-item");
                name = plate.Q<Label>(className: "hud-hit-name");
                name.enableRichText = false;
            }

            public void Show(Texture2D portrait, Texture2D icon, string username)
            {
                if (left > Duration - BurstDuration || pending is { Count: > 0 })
                {
                    pending ??= new Queue<(Texture2D, Texture2D, string)>();
                    pending.Enqueue((portrait, icon, username));
                }
                else Display(portrait, icon, username);
            }

            void Display(Texture2D portrait, Texture2D icon, string username)
            {
                driver.style.backgroundImage = portrait;
                driver.SetVisible(portrait != null);
                item.style.backgroundImage = icon;
                name.text = username;
                name.SetVisible(!string.IsNullOrEmpty(username));
                plate.AddToClassList("shown");
                left = Duration;
            }

            public void Tick(float dt)
            {
                if (left <= 0f) return;
                left -= dt;
                if (left <= Duration - BurstDuration && pending is { Count: > 0 })
                {
                    var next = pending.Dequeue();
                    Display(next.driver, next.item, next.name);
                }
                else if (left <= 0f) plate.RemoveFromClassList("shown");
            }
        }
    }
}
