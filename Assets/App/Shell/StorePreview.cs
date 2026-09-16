using System;
using Holostudio.App.Store;
using Holostudio.Avatar.Core;

namespace Holostudio.App.Shell
{
    /// <summary>Plays and stops weather for a preview. The sandbox and the app implement it over the weather system.</summary>
    public interface IWeatherPreview
    {
        void Play(string presetId);
        void Stop();
    }

    /// <summary>
    /// Trying something on before buying it: an outfit or a weather preset applied to the user's own character and
    /// reverted if they decline. Mandatory for anything worn or applied — it lowers refunds and raises conversion at
    /// once, and a store that cannot show the thing on your character is guessing for the user.
    ///
    /// This works only because ownership lives in the shell: <c>avatar.core</c> has no idea what an entitlement is, so
    /// an unowned outfit applies exactly like an owned one (02 §2.3 rule 5).
    /// </summary>
    public sealed class StorePreview
    {
        private readonly IWeatherPreview _weather;
        private IAvatarInstance _avatar;
        private AvatarReference _restoreReference;
        private string _restoreWeather;

        public StorePreview(IWeatherPreview weather = null)
        {
            _weather = weather;
        }

        /// <summary>What is being previewed right now, if anything.</summary>
        public string PreviewingSku { get; private set; }

        public bool IsPreviewing => PreviewingSku != null;

        /// <summary>
        /// Puts an outfit on the avatar. Fails without changing anything when the item cannot be previewed or the
        /// avatar refuses the change (a pose or outfit it does not accept).
        /// </summary>
        public bool PreviewOutfit(StoreItem item, IAvatarInstance avatar, OutfitId outfit)
        {
            if (item == null || !item.Previewable || avatar == null) return false;

            // One preview at a time, and the previous one is reverted *first*: otherwise the revert would run after the
            // new outfit is applied and undo it, restoring a reference from the previous preview.
            Cancel();

            var restore = avatar.Reference;
            if (!restore.TryWithOutfit(outfit, out var target)) return false;
            if (avatar.Apply(target) != ApplyResult.Accepted) return false;

            _avatar = avatar;
            _restoreReference = restore;
            PreviewingSku = item.Sku.Value;
            return true;
        }

        /// <summary>Starts weather for a preview, remembering what was playing so it can be put back.</summary>
        public bool PreviewWeather(StoreItem item, string presetId, string currentPresetId = null)
        {
            if (item == null || !item.Previewable || _weather == null || string.IsNullOrEmpty(presetId)) return false;

            Cancel();
            _restoreWeather = currentPresetId;
            _weather.Play(presetId);
            PreviewingSku = item.Sku.Value;
            return true;
        }

        /// <summary>The user declined: everything goes back to how it was.</summary>
        public void Cancel()
        {
            if (_avatar != null && _restoreReference != null)
            {
                _avatar.Apply(_restoreReference);
                _avatar = null;
                _restoreReference = null;
            }

            if (_weather != null && PreviewingSku != null && _restoreReference == null)
            {
                if (string.IsNullOrEmpty(_restoreWeather)) _weather.Stop();
                else _weather.Play(_restoreWeather);
                _restoreWeather = null;
            }

            PreviewingSku = null;
        }

        /// <summary>The user bought it: what is on screen stays, and there is nothing to revert to.</summary>
        public void Keep()
        {
            _avatar = null;
            _restoreReference = null;
            _restoreWeather = null;
            PreviewingSku = null;
        }
    }
}
