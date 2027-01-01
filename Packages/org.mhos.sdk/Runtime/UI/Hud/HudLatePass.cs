using System;
using UnityEngine;

namespace MHK.UI
{
    /// <summary>Runs an action after the race camera has moved, so name tags do not trail behind it.</summary>
    [DefaultExecutionOrder(1000)]
    [AddComponentMenu("")]
    public sealed class HudLatePass : MonoBehaviour
    {
        public Action Pass { get; set; }

        void LateUpdate() => Pass?.Invoke();
    }
}
