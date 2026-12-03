using System.IO;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;

namespace InteractiveShowcase.Tests
{
    // Re-register after each Play-mode domain reload; save the complete result tree.
    [InitializeOnLoad]
    internal sealed class ValidationResults : ICallbacks
    {
        static ValidationResults() => TestRunnerApi.RegisterTestCallback(new ValidationResults(), 1000);
        public void RunStarted(ITestAdaptor testsToRun) { }
        public void TestStarted(ITestAdaptor test) { }
        public void TestFinished(ITestResultAdaptor result) { }
        public void RunFinished(ITestResultAdaptor result)
        {
            string directory = SessionState.GetString("InteractiveShowcase.ValidationOutput", "");
            if (directory.Length > 0)
                TestRunnerApi.SaveResultToFile(result, Path.Combine(directory, "unity-tests.xml"));
        }
    }
}
