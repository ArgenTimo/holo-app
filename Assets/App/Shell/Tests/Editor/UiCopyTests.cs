using System;
using System.Collections.Generic;
using System.Linq;
using Holostudio.App.AR;
using NUnit.Framework;

namespace Holostudio.App.Shell.Tests
{
    /// <summary>
    /// 08 §8.8: the application never blames the user and never promises what it does not control. The rule holds for
    /// every text in the product, so it is checked over every text the product has rather than over the three that
    /// prompted it — a new message that breaks it fails here on the day it is added.
    ///
    /// The exact wording is pinned as well. Copy is reviewed, not edited in passing: a changed sentence should show up
    /// as a decision, the same way a changed public surface does.
    /// </summary>
    public sealed class UiCopyTests
    {
        private static IEnumerable<string> EveryText()
        {
            foreach (var message in new[] { UiCopy.Unsupported, UiCopy.CameraDenied })
            {
                yield return message.Title;
                yield return message.Body;
                foreach (var action in message.Actions) yield return action;
            }

            foreach (PlaneSearchHint hint in Enum.GetValues(typeof(PlaneSearchHint)))
                yield return UiCopy.PlaneSearch(hint);
        }

        [Test]
        public void Nothing_the_application_says_blames_the_user()
        {
            // A dark room and an old device are conditions, not mistakes, and not failures either.
            foreach (var word in new[] { "ошибка", "ошибк", "не удалось", "проблем", "неправильно", "неверно", "сбой" })
                foreach (var text in EveryText())
                    Assert.IsFalse(text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0,
                        $"'{word}' appears in \"{text}\"");
        }

        [Test]
        public void Nothing_the_application_says_promises_what_it_does_not_control()
        {
            foreach (var word in new[] { "сообщим", "уведомим", "напомним", "скоро", "гарантиру", "обязательно" })
                foreach (var text in EveryText())
                    Assert.IsFalse(text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0,
                        $"'{word}' appears in \"{text}\"");
        }

        [Test]
        public void The_unsupported_screen_says_pending_not_never_and_explains_nothing_technical()
        {
            Assert.IsTrue(UiCopy.Unsupported.Title.IndexOf("пока", StringComparison.OrdinalIgnoreCase) >= 0,
                "the list of devices grows, and the title says so");

            foreach (var term in new[] { "ARCore", "ARKit", "API", "SDK", "OpenGL", "Vulkan", "сенсор", "датчик", "версия" })
                Assert.IsFalse((UiCopy.Unsupported.Title + " " + UiCopy.Unsupported.Body)
                        .IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0,
                    $"'{term}' tells the user nothing they can act on");
        }

        [Test]
        public void Refusing_the_camera_leaves_a_way_to_stay()
        {
            Assert.AreEqual(2, UiCopy.CameraDenied.Actions.Count);
            Assert.AreEqual("Открыть настройки", UiCopy.CameraDenied.Actions[0]);
            Assert.AreEqual("Не сейчас", UiCopy.CameraDenied.Actions[1], "declining is a real choice, not a dead end");
        }

        [Test]
        public void The_three_search_messages_are_distinct_and_none_of_them_counts()
        {
            var messages = Enum.GetValues(typeof(PlaneSearchHint)).Cast<PlaneSearchHint>()
                .Select(UiCopy.PlaneSearch).ToList();

            Assert.AreEqual(3, messages.Distinct(StringComparer.Ordinal).Count(), "three states, three sentences");
            Assert.IsFalse(messages.Any(string.IsNullOrWhiteSpace));
            foreach (var text in messages)
                Assert.IsFalse(text.Any(char.IsDigit) || text.Contains("%"),
                    $"no counting and no percentage while nothing can be measured: \"{text}\"");
        }

        [Test]
        public void The_wording_is_what_was_written()
        {
            Assert.AreEqual("Ваше устройство пока не поддерживается", UiCopy.Unsupported.Title);
            Assert.AreEqual(
                "Для работы нужна поддержка дополненной реальности — её нет на этой модели. " +
                "Мы расширяем список устройств; загляните позже.",
                UiCopy.Unsupported.Body);

            Assert.AreEqual("Без доступа к камере работает только просмотр", UiCopy.CameraDenied.Title);
            Assert.AreEqual("Чтобы поставить персонажа в комнату, разрешите доступ в настройках.", UiCopy.CameraDenied.Body);

            Assert.AreEqual("Наведите камеру на пол", UiCopy.PlaneSearch(PlaneSearchHint.PointAtFloor));
            Assert.AreEqual("Медленно поводите телефоном из стороны в сторону", UiCopy.PlaneSearch(PlaneSearchHint.MoveSlowly));
            Assert.AreEqual("Нужно больше света и деталей на полу. Попробуйте другое место",
                UiCopy.PlaneSearch(PlaneSearchHint.ChangeConditions));
        }
    }
}
