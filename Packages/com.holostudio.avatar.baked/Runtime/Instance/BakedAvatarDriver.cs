using UnityEngine;

namespace Holostudio.Avatar.Baked
{
    /// <summary>
    /// Runs a baked avatar each frame. Added to the avatar root by the instance; the shell may set
    /// <see cref="GazeTarget"/> (the AR camera). Without one, the main camera is used.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-50)]
    public sealed class BakedAvatarDriver : MonoBehaviour
    {
        private BakedAvatarInstance _instance;

        /// <summary>What the character looks at. Null means the main camera.</summary>
        public Transform GazeTarget { get; set; }

        internal void Attach(BakedAvatarInstance instance) => _instance = instance;

        private void LateUpdate()
        {
            if (_instance == null) return;
            var target = GazeTarget != null ? GazeTarget : Camera.main != null ? Camera.main.transform : null;
            _instance.Tick(Time.deltaTime, target != null ? target.position : (Vector3?)null);
        }
    }
}
