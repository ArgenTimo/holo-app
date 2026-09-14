using System;
using System.Collections.Generic;
using UnityEngine;

namespace Holostudio.Avatar.Baked
{
    /// <summary>How an outfit variant is realised (03 §3.4).</summary>
    public enum BakedOutfitKind
    {
        /// <summary>Same mesh, different albedo set. Near free; carries most catalog volume.</summary>
        Texture = 0,

        /// <summary>A separate baked mesh sharing the skeleton. The swap is masked by the glitch.</summary>
        Mesh = 1,
    }

    [Serializable]
    public sealed class TextureOverride
    {
        /// <summary>Albedo on the base materials that this override replaces.</summary>
        public Texture original;

        public Texture replacement;
    }

    [Serializable]
    public sealed class BakedOutfit
    {
        public string outfitId;
        public BakedOutfitKind kind;

        /// <summary>Texture variant: albedo replacements, matched by original texture.</summary>
        public List<TextureOverride> textures = new List<TextureOverride>();

        /// <summary>Mesh variant: a prefab whose skinned meshes use bones with the base skeleton's names.</summary>
        public GameObject meshVariant;
    }

    /// <summary>Texture-driven blink (03 §3.7): a UV offset into a closed-eye region of the albedo.</summary>
    [Serializable]
    public sealed class BlinkSettings
    {
        /// <summary>BLINK_PRESENT: the closed-eye region is authored.</summary>
        public bool authored;

        /// <summary>The albedo texture that carries the eyes; identifies which material blinks.</summary>
        public Texture eyeAlbedo;

        public Vector2 closedOffset = new Vector2(0f, 0.5f);
        public Vector2 intervalSeconds = new Vector2(2f, 6f);
        [Min(0.02f)] public float closedSeconds = 0.12f;
    }

    /// <summary>Procedural idle layers (03 §3.6). Angles in degrees, times in seconds.</summary>
    [Serializable]
    public sealed class IdleSettings
    {
        public float breathingDegrees = 1.2f;
        [Min(0.5f)] public float breathingPeriod = 4.2f;
        public float weightShiftDegrees = 1.5f;
        [Min(1f)] public float weightShiftPeriod = 11f;
        public float headTurnDegrees = 6f;
        public Vector2 headTurnIntervalSeconds = new Vector2(4f, 9f);
        [Min(0.1f)] public float headTurnSeconds = 1.2f;
    }

    /// <summary>Head and eye aim toward the AR camera (03 §3.6).</summary>
    [Serializable]
    public sealed class GazeSettings
    {
        public bool enabled = true;
        [Range(0f, 90f)] public float maxYawDegrees = 55f;
        [Range(0f, 60f)] public float maxPitchDegrees = 25f;

        /// <summary>Beyond this yaw the target is behind the character and gaze releases smoothly.</summary>
        [Range(0f, 180f)] public float releaseYawDegrees = 110f;

        [Range(0f, 1f)] public float neckWeight = 0.35f;
        [Range(0f, 1f)] public float headWeight = 0.65f;
        [Range(0f, 1f)] public float eyeWeight = 1f;
        [Min(0.01f)] public float smoothingSeconds = 0.25f;
    }

    /// <summary>LICENCE_DECLARED (06 §6.6): source, plan, date, rights summary.</summary>
    [Serializable]
    public sealed class LicenceDeclaration
    {
        public string source;
        public string plan;
        public string date;
        [TextArea] public string rightsSummary;
    }

    /// <summary>
    /// Everything needed to build one baked character. Delivered in the character's bundle; what the character may do
    /// is declared by its catalog entry, never by this asset (03 §3.2).
    /// </summary>
    [CreateAssetMenu(menuName = "Holostudio/Baked Character", fileName = "BakedCharacter")]
    public sealed class BakedCharacterDefinition : ScriptableObject
    {
        public string characterId;

        /// <summary>Humanoid model: feet at origin, facing +Z, metres.</summary>
        public GameObject prefab;

        public List<BakedOutfit> outfits = new List<BakedOutfit>();

        /// <summary>Pose used when the character does not declare pose.library.</summary>
        public string defaultPoseId;

        public BlinkSettings blink = new BlinkSettings();
        public IdleSettings idle = new IdleSettings();
        public GazeSettings gaze = new GazeSettings();
        public LicenceDeclaration licence = new LicenceDeclaration();

        /// <summary>POSE_VALIDATED: pose ids visually checked on this character (03 §3.5).</summary>
        public List<string> validatedPoses = new List<string>();

        /// <summary>NO_BAKED_LIGHT: albedo checked for baked shadow and AO (06 §6.4). Not machine-verifiable.</summary>
        public ImportAttestation albedoLightingChecked = new ImportAttestation();

        public BakedOutfit FindOutfit(string outfitId) => outfits.Find(o => o != null && o.outfitId == outfitId);
    }
}
