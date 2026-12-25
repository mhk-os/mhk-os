using System.Collections.Generic;
using UnityEngine;

namespace MHK.Karts
{
    /// <summary>Hides the wheels of a kart model without affecting how the whole kart is hidden.</summary>
    public sealed class KartWheelVisibility
    {
        readonly Renderer[] renderers;
        bool hidden;

        public KartWheelVisibility(KartModel model)
        {
            var list = new List<Renderer>();
            if (model != null)
            {
                Collect(model.frontWheels, list);
                Collect(model.rearWheels, list);
            }
            renderers = list.ToArray();
        }

        public void Update(bool hide)
        {
            if (hide == hidden) return;
            hidden = hide;
            foreach (var r in renderers)
                if (r != null) r.forceRenderingOff = hide;
        }

        static void Collect(Transform[] wheels, List<Renderer> list)
        {
            foreach (var w in wheels)
            {
                if (w == null) continue;
                foreach (var r in w.GetComponentsInChildren<Renderer>(true))
                    if ((r is MeshRenderer || r is SkinnedMeshRenderer) && !list.Contains(r)) list.Add(r);
            }
        }
    }
}
