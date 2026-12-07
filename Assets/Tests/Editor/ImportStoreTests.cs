using System;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace StageReadyVR.Import.Tests
{
    public class ImportStoreTests
    {
        string dir;
        ImportStore store;

        [SetUp]
        public void SetUp()
        {
            dir = Path.Combine(UnityEngine.Application.temporaryCachePath, "import-tests-" + Guid.NewGuid().ToString("N"));
            store = new ImportStore(dir);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }

        static byte[] Text(string s) { return new UTF8Encoding(false).GetBytes(s); }

        [Test]
        public void SavesAndReadsBackText()
        {
            SaveResult r = store.Save(Text("Hello team."), "talk.txt", ImportKind.Script);
            Assert.IsTrue(r.Success, r.Message);

            Assert.IsTrue(store.TryReadText(r.File.id, out string text, out string error), error);
            Assert.AreEqual("Hello team.", text);
        }

        [Test]
        public void SavesPdfAndExposesPath()
        {
            SaveResult r = store.Save(ImportValidatorTests.MinimalPdf(), "deck.pdf", ImportKind.Presentation);
            Assert.IsTrue(r.Success, r.Message);

            string path = store.GetPresentationPath(r.File.id);
            Assert.IsTrue(File.Exists(path));
            Assert.IsTrue(path.StartsWith(Path.GetFullPath(dir)));
        }

        [Test]
        public void StoredNameIsGeneratedNotClientControlled()
        {
            SaveResult r = store.Save(Text("x"), "../../escape.txt", ImportKind.Script);
            Assert.IsTrue(r.Success);
            Assert.AreEqual("escape.txt", r.File.displayName);
            StringAssert.IsMatch("^[0-9a-f]{32}\\.txt$", r.File.storedFileName);
            Assert.IsFalse(File.Exists(Path.Combine(dir, "..", "..", "escape.txt")));
        }

        [Test]
        public void ListSurvivesReloadNewestFirst()
        {
            store.Save(Text("one"), "one.txt", ImportKind.Script);
            store.Save(Text("two"), "two.txt", ImportKind.Script);

            var reloaded = new ImportStore(dir);
            var list = reloaded.List();
            Assert.AreEqual(2, list.Count);
            Assert.AreEqual("two.txt", list[0].displayName);
        }

        [Test]
        public void InvalidFileIsNotStored()
        {
            SaveResult r = store.Save(Text("   "), "blank.txt", ImportKind.Script);
            Assert.IsFalse(r.Success);
            Assert.AreEqual(0, store.List().Count);
        }

        [Test]
        public void CorruptIndexRecoversToEmptyAndStillSaves()
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "index.json"), "{ not json at all");

            Assert.AreEqual(0, store.List().Count);
            Assert.IsTrue(store.Save(Text("fresh"), "a.txt", ImportKind.Script).Success);
            Assert.AreEqual(1, store.List().Count);
        }

        [Test]
        public void TamperedIndexEntryWithTraversalIsIgnored()
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "index.json"),
                "{\"files\":[{\"id\":\"x\",\"displayName\":\"p\",\"kind\":0,\"storedFileName\":\"../../secret.txt\",\"sizeBytes\":1,\"importedAtUtc\":\"\"}]}");

            Assert.AreEqual(0, store.List().Count);
            Assert.IsFalse(store.TryReadText("x", out _, out _));
        }

        [Test]
        public void MissingFileIsHiddenAndReadFailsCleanly()
        {
            SaveResult r = store.Save(Text("gone soon"), "a.txt", ImportKind.Script);
            File.Delete(Path.Combine(dir, r.File.storedFileName));

            Assert.AreEqual(0, store.List().Count);
            Assert.IsFalse(store.TryReadText(r.File.id, out _, out string error));
            Assert.IsNotEmpty(error);
        }

        [Test]
        public void DeleteRemovesFileAndEntry()
        {
            SaveResult r = store.Save(Text("bye"), "a.txt", ImportKind.Script);
            Assert.IsTrue(store.Delete(r.File.id));
            Assert.AreEqual(0, store.List().Count);
            Assert.IsFalse(File.Exists(Path.Combine(dir, r.File.storedFileName)));
            Assert.IsFalse(store.Delete(r.File.id));
        }

        [Test]
        public void ReadingAPresentationAsTextFails()
        {
            SaveResult r = store.Save(ImportValidatorTests.MinimalPdf(), "deck.pdf", ImportKind.Presentation);
            Assert.IsFalse(store.TryReadText(r.File.id, out _, out _));
        }

        [Test]
        public void NoActivePresentationByDefault()
        {
            store.Save(ImportValidatorTests.MinimalPdf(), "deck.pdf", ImportKind.Presentation);
            Assert.IsNull(store.GetActivePresentation());
        }

        [Test]
        public void ActivePresentationSurvivesReloadAndLaterImports()
        {
            SaveResult deck = store.Save(ImportValidatorTests.MinimalPdf(), "deck.pdf", ImportKind.Presentation);
            Assert.IsTrue(store.SetActivePresentation(deck.File.id));

            store.Save(Text("later"), "later.txt", ImportKind.Script);

            ImportedFile active = new ImportStore(dir).GetActivePresentation();
            Assert.IsNotNull(active);
            Assert.AreEqual(deck.File.id, active.id);
        }

        [Test]
        public void ScriptCannotBeActivePresentation()
        {
            SaveResult script = store.Save(Text("words"), "talk.txt", ImportKind.Script);
            Assert.IsFalse(store.SetActivePresentation(script.File.id));
            Assert.IsFalse(store.SetActivePresentation("not-an-id"));
            Assert.IsNull(store.GetActivePresentation());
        }

        [Test]
        public void ClearingActivePresentationWorks()
        {
            SaveResult deck = store.Save(ImportValidatorTests.MinimalPdf(), "deck.pdf", ImportKind.Presentation);
            store.SetActivePresentation(deck.File.id);
            Assert.IsTrue(store.SetActivePresentation(null));
            Assert.IsNull(store.GetActivePresentation());
        }

        [Test]
        public void DeletingActivePresentationClearsIt()
        {
            SaveResult deck = store.Save(ImportValidatorTests.MinimalPdf(), "deck.pdf", ImportKind.Presentation);
            store.SetActivePresentation(deck.File.id);
            store.Delete(deck.File.id);
            Assert.IsNull(store.GetActivePresentation());
        }

        [Test]
        public void ActivePresentationWithMissingFileReadsAsNone()
        {
            SaveResult deck = store.Save(ImportValidatorTests.MinimalPdf(), "deck.pdf", ImportKind.Presentation);
            store.SetActivePresentation(deck.File.id);
            File.Delete(Path.Combine(dir, deck.File.storedFileName));
            Assert.IsNull(store.GetActivePresentation());
        }

        [Test]
        public void TamperedActiveIdIsIgnored()
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "index.json"),
                "{\"files\":[],\"activePresentationId\":\"../../secret\"}");
            Assert.IsNull(store.GetActivePresentation());
        }
    
        [Test]
        public void IndexCardsAreReadableAsText()
        {
            SaveResult r = store.Save(Text("Hook\n\nPoint"), "cards.txt", ImportKind.IndexCards);
            Assert.IsTrue(r.Success, r.Message);
            Assert.AreEqual(ImportKind.IndexCards, r.File.kind);
            Assert.IsTrue(store.TryReadText(r.File.id, out string text, out _));
            Assert.AreEqual("Hook\n\nPoint", text);
        }

        [Test]
        public void PdfNotesKeepTheirKindAndArePdfBacked()
        {
            SaveResult r = store.Save(ImportValidatorTests.MinimalPdf(), "cards.pdf", ImportKind.IndexCards);
            Assert.IsTrue(r.File.IsPdf);
            StringAssert.EndsWith(".pdf", r.File.storedFileName);
            Assert.IsNotNull(store.GetPdfPath(r.File.id));
            Assert.IsNull(store.GetPresentationPath(r.File.id), "cards are never projected");
            Assert.IsFalse(store.TryReadText(r.File.id, out _, out _));
        }

        [Test]
        public void SlidesAndNotesSurviveReloadIndependently()
        {
            SaveResult deck = store.Save(ImportValidatorTests.MinimalPdf(), "deck.pdf", ImportKind.Presentation);
            SaveResult script = store.Save(Text("words"), "talk.txt", ImportKind.Script);
            SaveResult cards = store.Save(Text("one"), "cards.txt", ImportKind.IndexCards);
            Assert.IsTrue(store.SetActive(SessionSlot.Presentation, deck.File.id));
            Assert.IsTrue(store.SetActive(SessionSlot.Teleprompter, script.File.id));

            var reloaded = new ImportStore(dir);
            Assert.AreEqual(deck.File.id, reloaded.GetActivePresentation().id);
            Assert.AreEqual(script.File.id, reloaded.GetActive(SessionSlot.Teleprompter).id);

            Assert.IsTrue(reloaded.SetActive(SessionSlot.Held, cards.File.id));
            reloaded = new ImportStore(dir);
            Assert.AreEqual(deck.File.id, reloaded.GetActivePresentation().id, "the slides never depend on the notes");
            Assert.AreEqual(cards.File.id, reloaded.GetActive(SessionSlot.Held).id);
        }

        // both are driven by the left stick, so only one of them can be in a session
        [Test]
        public void TeleprompterAndHeldReplaceEachOther()
        {
            SaveResult script = store.Save(Text("words"), "talk.txt", ImportKind.Script);
            SaveResult cards = store.Save(Text("one"), "cards.txt", ImportKind.IndexCards);

            Assert.IsTrue(store.SetActive(SessionSlot.Held, cards.File.id, out SessionSlot? cleared));
            Assert.IsNull(cleared, "nothing else was chosen");

            Assert.IsTrue(store.SetActive(SessionSlot.Teleprompter, script.File.id, out cleared));
            Assert.AreEqual(SessionSlot.Held, cleared);
            Assert.IsNull(store.GetActive(SessionSlot.Held));
            Assert.AreEqual(script.File.id, store.GetActive(SessionSlot.Teleprompter).id);

            Assert.IsTrue(store.SetActive(SessionSlot.Held, script.File.id, out cleared));
            Assert.AreEqual(SessionSlot.Teleprompter, cleared);
            Assert.IsNull(store.GetActive(SessionSlot.Teleprompter));
            Assert.AreEqual(script.File.id, store.GetActive(SessionSlot.Held).id);
        }

        [Test]
        public void ClearingOneNotesSlotLeavesTheOther()
        {
            SaveResult cards = store.Save(Text("one"), "cards.txt", ImportKind.IndexCards);
            Assert.IsTrue(store.SetActive(SessionSlot.Held, cards.File.id));
            Assert.IsTrue(store.SetActive(SessionSlot.Teleprompter, null, out SessionSlot? cleared));
            Assert.IsNull(cleared);
            Assert.AreEqual(cards.File.id, store.GetActive(SessionSlot.Held).id);
        }

        [Test]
        public void ChoosingTheSlidesNeverClearsTheNotes()
        {
            SaveResult deck = store.Save(ImportValidatorTests.MinimalPdf(), "deck.pdf", ImportKind.Presentation);
            SaveResult cards = store.Save(Text("one"), "cards.txt", ImportKind.IndexCards);
            Assert.IsTrue(store.SetActive(SessionSlot.Held, cards.File.id));
            Assert.IsTrue(store.SetActive(SessionSlot.Presentation, deck.File.id, out SessionSlot? cleared));
            Assert.IsNull(cleared);
            Assert.AreEqual(cards.File.id, store.GetActive(SessionSlot.Held).id);
        }

        // an index saved before the rule may hold both; the teleprompter had the stick then, so it stays
        [Test]
        public void SavedIndexWithBothKeepsTheTeleprompter()
        {
            SaveResult script = store.Save(Text("words"), "talk.txt", ImportKind.Script);
            SaveResult cards = store.Save(Text("one"), "cards.txt", ImportKind.IndexCards);
            string path = Path.Combine(dir, "index.json");
            string json = File.ReadAllText(path);
            json = json.Replace("\"activeTeleprompterId\":\"\"", "\"activeTeleprompterId\":\"" + script.File.id + "\"")
                       .Replace("\"activeHeldId\":\"\"", "\"activeHeldId\":\"" + cards.File.id + "\"");
            File.WriteAllText(path, json);

            var reloaded = new ImportStore(dir);
            Assert.AreEqual(script.File.id, reloaded.GetActive(SessionSlot.Teleprompter)?.id, "the test index was not written as intended");
            Assert.IsNull(reloaded.GetActive(SessionSlot.Held));
        }

        [Test]
        public void SlotsOnlyAcceptFittingFiles()
        {
            SaveResult deck = store.Save(ImportValidatorTests.MinimalPdf(), "deck.pdf", ImportKind.Presentation);
            SaveResult pdfScript = store.Save(ImportValidatorTests.MinimalPdf(), "talk.pdf", ImportKind.Script);
            SaveResult cards = store.Save(Text("one"), "cards.txt", ImportKind.IndexCards);

            Assert.IsFalse(store.SetActive(SessionSlot.Held, deck.File.id), "slides are never held");
            Assert.IsFalse(store.SetActive(SessionSlot.Teleprompter, pdfScript.File.id), "pdf pages cannot scroll");
            Assert.IsFalse(store.SetActive(SessionSlot.Teleprompter, cards.File.id), "cards are not a scrolling script");
            Assert.IsFalse(store.SetActive(SessionSlot.Presentation, cards.File.id));
            Assert.IsFalse(store.SetActive(SessionSlot.Held, "not-an-id"));

            Assert.IsTrue(store.SetActive(SessionSlot.Held, pdfScript.File.id));
            Assert.IsNull(store.GetActive(SessionSlot.Teleprompter));
        }

        [Test]
        public void ClearingAndDeletingClearsEverySlotHoldingTheFile()
        {
            SaveResult script = store.Save(Text("words"), "talk.txt", ImportKind.Script);
            Assert.IsTrue(store.SetActive(SessionSlot.Held, script.File.id));
            Assert.IsTrue(store.SetActive(SessionSlot.Held, null));
            Assert.IsNull(store.GetActive(SessionSlot.Held));

            store.SetActive(SessionSlot.Held, script.File.id);
            store.SetActive(SessionSlot.Teleprompter, script.File.id);
            store.Delete(script.File.id);
            Assert.IsNull(store.GetActive(SessionSlot.Held));
            Assert.IsNull(store.GetActive(SessionSlot.Teleprompter));
        }

        [Test]
        public void TamperedSlotIdsAreIgnored()
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "index.json"),
                "{\"version\":2,\"files\":[],\"activeHeldId\":\"../../secret\",\"activeTeleprompterId\":\"x\"}");
            Assert.IsNull(store.GetActive(SessionSlot.Held));
            Assert.IsNull(store.GetActive(SessionSlot.Teleprompter));
        }

        // an index from before the split must keep showing the same notes in the same place
        [TestCase(1, 1, true)]
        [TestCase(1, -1, true)]
        [TestCase(0, 1, false)]
        [TestCase(1, 0, false)]
        public void OldSharedNotesSlotMigratesToWhereItWasShown(int scriptDisplay, int teleprompterEnabled, bool onTeleprompter)
        {
            SaveResult script = store.Save(Text("words"), "talk.txt", ImportKind.Script);
            WriteOldIndex(script.File, scriptDisplay, teleprompterEnabled);

            var reloaded = new ImportStore(dir);
            Assert.AreEqual(onTeleprompter ? script.File.id : null, reloaded.GetActive(SessionSlot.Teleprompter)?.id);
            Assert.AreEqual(onTeleprompter ? null : script.File.id, reloaded.GetActive(SessionSlot.Held)?.id);
        }

        [Test]
        public void OldCardsSetToTeleprompterStayHeld()
        {
            SaveResult cards = store.Save(Text("a\n\nb"), "cards.txt", ImportKind.IndexCards);
            WriteOldIndex(cards.File, 1, 1);
            Assert.AreEqual(cards.File.id, new ImportStore(dir).GetActive(SessionSlot.Held).id);
        }

        [Test]
        public void MigrationIsWrittenOnceAndSurvivesTheNextSave()
        {
            SaveResult script = store.Save(Text("words"), "talk.txt", ImportKind.Script);
            WriteOldIndex(script.File, 1, 1);

            var migrated = new ImportStore(dir);
            migrated.Save(Text("more"), "other.txt", ImportKind.Script);
            Assert.AreEqual(script.File.id, new ImportStore(dir).GetActive(SessionSlot.Teleprompter).id);
            StringAssert.Contains("\"version\":2", File.ReadAllText(Path.Combine(dir, "index.json")));
        }

        [Test]
        public void TeleprompterPaceDefaultsToMediumAndPersists()
        {
            Assert.AreEqual(TeleprompterPace.Medium, store.GetTeleprompterPace());
            Assert.IsTrue(store.SetTeleprompterPace(TeleprompterPace.Fast));
            Assert.AreEqual(TeleprompterPace.Fast, new ImportStore(dir).GetTeleprompterPace());
            Assert.IsFalse(store.SetTeleprompterPace((TeleprompterPace)9));
        }

        void WriteOldIndex(ImportedFile file, int scriptDisplay, int teleprompterEnabled)
        {
            string json = "{\"files\":[" + JsonUtility.ToJson(file) + "],\"activeNotesId\":\"" + file.id
                + "\",\"scriptDisplay\":" + scriptDisplay + ",\"teleprompterEnabled\":" + teleprompterEnabled + "}";
            File.WriteAllText(Path.Combine(dir, "index.json"), json);
        }
    }
}
