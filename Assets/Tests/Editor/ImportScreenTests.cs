using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace StageReadyVR.Import.Tests
{
    public class ImportScreenTests
    {
        GameObject menu;
        GameObject panel;
        ImportScreen screen;

        [SetUp]
        public void SetUp()
        {
            menu = new GameObject("menu");
            panel = new GameObject("panel");
            screen = panel.AddComponent<ImportScreen>();

            var so = new SerializedObject(screen);
            so.FindProperty("menuPanel").objectReferenceValue = menu;
            so.ApplyModifiedPropertiesWithoutUndo();

            panel.SetActive(false);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(menu);
            Object.DestroyImmediate(panel);
        }

        static ImportedFile File(string name, ImportKind kind, long size)
        {
            // stored names keep the uploaded extension, which is how the list tells txt from pdf
            return new ImportedFile { id = name, displayName = name, kind = kind, sizeBytes = size, storedFileName = name };
        }

        [Test]
        public void OpenShowsScreenAndHidesMenu()
        {
            screen.Open();
            Assert.IsTrue(panel.activeSelf);
            Assert.IsFalse(menu.activeSelf);
        }

        [Test]
        public void CloseRestoresMenuAndHidesScreen()
        {
            screen.Open();
            screen.Close();
            Assert.IsFalse(panel.activeSelf);
            Assert.IsTrue(menu.activeSelf);
        }

        [Test]
        public void CloseRaisesClosedForTheMenuToRefresh()
        {
            int closed = 0;
            screen.Closed += () => closed++;
            screen.Open();
            screen.Close();
            Assert.AreEqual(1, closed);
        }

        [Test]
        public void OpenFromRemembersWhichPanelToRestore()
        {
            var review = new GameObject("review");
            try
            {
                screen.OpenFrom(review);
                Assert.IsFalse(review.activeSelf);
                screen.Close();
                Assert.IsTrue(review.activeSelf);
            }
            finally
            {
                Object.DestroyImmediate(review);
            }
        }

        [Test]
        public void EmptyListSaysSo()
        {
            Assert.AreEqual("No files imported yet.", ImportScreen.FormatList(new List<ImportedFile>(), 0, 3));
            Assert.AreEqual("No files imported yet.", ImportScreen.FormatList(null, 0, 3));
        }

        [Test]
        public void ListShowsKindAndSizeAndMarksTheSelection()
        {
            var list = new List<ImportedFile>
            {
                File("deck.pdf", ImportKind.Presentation, 2 * 1024 * 1024),
                File("talk.txt", ImportKind.Script, 300)
            };
            Assert.AreEqual("   deck.pdf (slides, pdf, 2.0 MB)\n> talk.txt (script, txt, 300 B)", ImportScreen.FormatList(list, 1, 3));
        }

        [Test]
        public void ListWindowFollowsTheSelectionWithNotesAboveAndBelow()
        {
            var list = new List<ImportedFile>();
            for (int i = 0; i < 7; i++) list.Add(File("f" + i + ".txt", ImportKind.Script, 10));

            string top = ImportScreen.FormatList(list, 0, 3);
            StringAssert.StartsWith("> f0.txt", top);
            StringAssert.EndsWith("4 more below", top);

            string middle = ImportScreen.FormatList(list, 3, 3);
            StringAssert.StartsWith("2 more above", middle);
            StringAssert.Contains("> f3.txt", middle);
            StringAssert.DoesNotContain("f1.txt", middle);
            StringAssert.EndsWith("2 more below", middle);

            string bottom = ImportScreen.FormatList(list, 6, 3);
            StringAssert.Contains("> f6.txt", bottom);
            StringAssert.DoesNotContain("more below", bottom);
        }

        [TestCase(0L, "0 B")]
        [TestCase(1023L, "1023 B")]
        [TestCase(1024L, "1 KB")]
        [TestCase(1025L, "2 KB")]
        [TestCase(1536L * 1024, "1.5 MB")]
        public void FormatsSizes(long bytes, string expected)
        {
            Assert.AreEqual(expected, ImportScreen.FormatSize(bytes));
        }

        [Test]
        public void PresentationStepGoesNoneThenEachDeckThenNoneAndBack()
        {
            var list = new List<ImportedFile>
            {
                File("a.pdf", ImportKind.Presentation, 1),
                File("talk.txt", ImportKind.Script, 1),
                File("b.pdf", ImportKind.Presentation, 1)
            };
            Assert.AreEqual("a.pdf", ImportScreen.StepId(list, SessionSlot.Presentation, null, 1));
            Assert.AreEqual("b.pdf", ImportScreen.StepId(list, SessionSlot.Presentation, "a.pdf", 1));
            Assert.IsNull(ImportScreen.StepId(list, SessionSlot.Presentation, "b.pdf", 1));
            Assert.AreEqual("b.pdf", ImportScreen.StepId(list, SessionSlot.Presentation, null, -1));
            Assert.IsNull(ImportScreen.StepId(list, SessionSlot.Presentation, "a.pdf", -1));
        }

        [Test]
        public void StepWithNothingFittingStaysNone()
        {
            var list = new List<ImportedFile> { File("deck.pdf", ImportKind.Presentation, 1) };
            Assert.IsNull(ImportScreen.StepId(list, SessionSlot.Held, null, 1));
            Assert.IsNull(ImportScreen.StepId(null, SessionSlot.Teleprompter, null, -1));
        }

        [Test]
        public void StepRestartsFromUnknownId()
        {
            var list = new List<ImportedFile> { File("a.pdf", ImportKind.Presentation, 1) };
            Assert.AreEqual("a.pdf", ImportScreen.StepId(list, SessionSlot.Presentation, "deleted", 1));
        }

        [Test]
        public void TeleprompterStepSkipsCardsAndPdfScripts()
        {
            var list = new List<ImportedFile>
            {
                File("cards.txt", ImportKind.IndexCards, 1),
                File("talk.pdf", ImportKind.Script, 1),
                File("talk.txt", ImportKind.Script, 1)
            };
            Assert.AreEqual("talk.txt", ImportScreen.StepId(list, SessionSlot.Teleprompter, null, 1));
            Assert.IsNull(ImportScreen.StepId(list, SessionSlot.Teleprompter, "talk.txt", 1));
        }

        [Test]
        public void HeldStepOffersCardsAndEveryScript()
        {
            var list = new List<ImportedFile>
            {
                File("cards.txt", ImportKind.IndexCards, 1),
                File("deck.pdf", ImportKind.Presentation, 1),
                File("talk.pdf", ImportKind.Script, 1)
            };
            Assert.AreEqual("cards.txt", ImportScreen.StepId(list, SessionSlot.Held, null, 1));
            Assert.AreEqual("talk.pdf", ImportScreen.StepId(list, SessionSlot.Held, "cards.txt", 1));
            Assert.IsNull(ImportScreen.StepId(list, SessionSlot.Held, "talk.pdf", 1));
        }

        [Test]
        public void SlotLabelsNameTheFileOrNone()
        {
            Assert.AreEqual("Slides: none", ImportScreen.FormatSlot(SessionSlot.Presentation, null));
            Assert.AreEqual("Slides: deck.pdf", ImportScreen.FormatSlot(SessionSlot.Presentation, File("deck.pdf", ImportKind.Presentation, 1)));
            Assert.AreEqual("Teleprompter: talk.txt", ImportScreen.FormatSlot(SessionSlot.Teleprompter, File("talk.txt", ImportKind.Script, 1)));
            Assert.AreEqual("Held: cards.txt (cards)", ImportScreen.FormatSlot(SessionSlot.Held, File("cards.txt", ImportKind.IndexCards, 1)));
        }

        [Test]
        public void ClearedNotesAreExplained()
        {
            StringAssert.StartsWith("Held notes cleared", ImportScreen.ClearedMessage(SessionSlot.Held));
            StringAssert.StartsWith("Teleprompter cleared", ImportScreen.ClearedMessage(SessionSlot.Teleprompter));
            foreach (SessionSlot slot in new[] { SessionSlot.Held, SessionSlot.Teleprompter })
                Assert.IsFalse(ImportScreen.ClearedMessage(slot).IndexOfAny(new[] { '\u2014', '\u2013' }) >= 0, "no dashes in ui strings");
        }
    }
}
