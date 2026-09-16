using System;
using System.Collections.Generic;
using Holostudio.App.AR;

namespace Holostudio.App.Shell
{
    /// <summary>One thing the application says: a title, a body, and the actions offered with it.</summary>
    public readonly struct UiMessage
    {
        public UiMessage(string title, string body, params string[] actions)
        {
            Title = title ?? string.Empty;
            Body = body ?? string.Empty;
            Actions = actions ?? Array.Empty<string>();
        }

        public string Title { get; }
        public string Body { get; }

        /// <summary>Buttons offered, in order. Empty where the message offers nothing to press.</summary>
        public IReadOnlyList<string> Actions { get; }
    }

    /// <summary>
    /// Everything the application says to the user, in one place. It is the first user-facing text in this codebase,
    /// and it is kept together so the tone cannot drift screen by screen — the rule it follows is written in 08 §8.8:
    /// the application never blames the user and never promises what it does not control.
    ///
    /// Not a localisation system. There is one language here and no rule has been written for a second; when there is
    /// one, this is the single place it replaces.
    /// </summary>
    public static class UiCopy
    {
        /// <summary>
        /// Shown at launch, before onboarding, when the device is declared unsupported (05 §5.6). No technical reason:
        /// naming an API or a sensor tells the user nothing they can act on. One button, and it promises nothing —
        /// collecting an address against "we will let you know" would be a promise we do not control.
        /// </summary>
        public static UiMessage Unsupported { get; } = new UiMessage(
            "Ваше устройство пока не поддерживается",
            "Для работы нужна поддержка дополненной реальности — её нет на этой модели. " +
            "Мы расширяем список устройств; загляните позже.",
            "Понятно");

        /// <summary>
        /// Shown when camera permission was refused. Browsing keeps working, so "Не сейчас" is a real choice and not a
        /// dead end (08 §8.7).
        /// </summary>
        public static UiMessage CameraDenied { get; } = new UiMessage(
            "Без доступа к камере работает только просмотр",
            "Чтобы поставить персонажа в комнату, разрешите доступ в настройках.",
            "Открыть настройки", "Не сейчас");

        /// <summary>
        /// What the searching screen says. Nothing here is phrased as a failure: the user has done nothing wrong, and
        /// a room that takes a while to scan is ordinary.
        /// </summary>
        public static string PlaneSearch(PlaneSearchHint hint)
        {
            switch (hint)
            {
                case PlaneSearchHint.MoveSlowly: return "Медленно поводите телефоном из стороны в сторону";
                case PlaneSearchHint.ChangeConditions: return "Нужно больше света и деталей на полу. Попробуйте другое место";
                default: return "Наведите камеру на пол";
            }
        }
    }
}
