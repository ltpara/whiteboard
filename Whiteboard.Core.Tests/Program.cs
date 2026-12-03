using System;
using System.IO;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.Core.Tests
{
    internal static class Program
    {
        private static int Main()
        {
            try
            {
                DocumentPackageRoundTripsAllPagesAndElements();
                SavingReplacesAnExistingPackage();
                DocumentValidationRejectsInvalidData();
                CommandHistorySupportsUndoRedoAndBranching();
                Console.WriteLine("All core verification checks passed.");
                return 0;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception);
                return 1;
            }
        }

        private static void DocumentPackageRoundTripsAllPagesAndElements()
        {
            string path = NewTemporaryPath();
            try
            {
                var original = BoardDocument.CreateNew("单元测试课件");
                original.Pages[0].Elements.Add(BoardElement.CreateText(40, 50));
                original.Pages[0].Elements.Add(BoardElement.CreateShape(BoardElementType.Ellipse, 200, 120));
                var secondPage = BoardPage.Create("页面 2");
                secondPage.Elements.Add(BoardElement.CreateShape(BoardElementType.Rectangle, 300, 200));
                original.Pages.Add(secondPage);

                var store = new BoardDocumentStore();
                store.Save(path, original);
                var loaded = store.Open(path);

                Assert(loaded.Id == original.Id, "Document ID did not round-trip.");
                Assert(loaded.Title == original.Title, "Document title did not round-trip.");
                Assert(loaded.Pages.Count == 2, "Page order/count did not round-trip.");
                Assert(loaded.Pages[0].Elements.Count == 2, "First page elements did not round-trip.");
                Assert(loaded.Pages[0].Elements[1].Type == BoardElementType.Ellipse, "Element type did not round-trip.");
                Assert(loaded.Pages[1].Elements[0].Left == 300, "Element position did not round-trip.");
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        private static void SavingReplacesAnExistingPackage()
        {
            string path = NewTemporaryPath();
            try
            {
                var store = new BoardDocumentStore();
                var document = BoardDocument.CreateNew("第一版");
                store.Save(path, document);
                document.Title = "第二版";
                store.Save(path, document);
                Assert(store.Open(path).Title == "第二版", "Saving over an existing package failed.");
                Assert(!File.Exists(path + ".tmp"), "Temporary file was left behind after save.");
            }
            finally
            {
                DeleteIfExists(path);
                DeleteIfExists(path + ".tmp");
            }
        }

        private static void DocumentValidationRejectsInvalidData()
        {
            var document = BoardDocument.CreateNew();
            document.Pages[0].Elements.Add(BoardElement.CreateText(0, 0));
            document.Pages[0].Elements[0].FontSize = -1;
            AssertThrows<InvalidOperationException>(document.Validate, "Negative font size should be rejected.");

            document = BoardDocument.CreateNew();
            var duplicatePage = BoardPage.Create("Duplicate");
            duplicatePage.Id = document.Pages[0].Id;
            document.Pages.Add(duplicatePage);
            AssertThrows<InvalidOperationException>(document.Validate, "Duplicate page IDs should be rejected.");

            document = BoardDocument.CreateNew();
            var element = BoardElement.CreateText(0, 0);
            document.Pages[0].Elements.Add(element);
            var secondPage = BoardPage.Create("页面 2");
            secondPage.Elements.Add(new BoardElement
            {
                Id = element.Id,
                Type = BoardElementType.Rectangle,
                Width = 20,
                Height = 20
            });
            document.Pages.Add(secondPage);
            AssertThrows<InvalidOperationException>(document.Validate, "Duplicate element IDs should be rejected.");
        }

        private static void CommandHistorySupportsUndoRedoAndBranching()
        {
            var history = new CommandHistory();
            int value = 0;
            var first = new UndoableCommand("set one", () => value = 1, () => value = 0);
            history.Execute(first);
            Assert(value == 1 && history.CanUndo, "Execute did not update command history.");
            history.Undo();
            Assert(value == 0 && history.CanRedo, "Undo did not restore the previous value.");
            history.Redo();
            Assert(value == 1 && !history.CanRedo, "Redo did not reapply the command.");
            history.Undo();
            history.Execute(new UndoableCommand("set two", () => value = 2, () => value = 0));
            Assert(value == 2 && !history.CanRedo, "A new command did not discard the redo branch.");
        }

        private static string NewTemporaryPath()
        {
            return Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".wboard");
        }

        private static void DeleteIfExists(string path)
        {
            if (File.Exists(path)) File.Delete(path);
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void AssertThrows<TException>(Action action, string message) where TException : Exception
        {
            try
            {
                action();
            }
            catch (TException)
            {
                return;
            }

            throw new InvalidOperationException(message);
        }
    }
}
