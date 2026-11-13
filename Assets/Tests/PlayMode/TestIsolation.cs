using System.Collections.Generic;
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using Stateless.Tests;
using UnityEngine;
using UnityEngine.SceneManagement;

[assembly: TestIsolationAction]

namespace Stateless.Tests
{
    /// <summary>
    /// Applied to every test in this assembly: records the scene root objects before the test and destroys
    /// any root created during it afterwards, so no test can leak walls/rooms/players into the next one.
    /// </summary>
    [System.AttributeUsage(System.AttributeTargets.Assembly)]
    public sealed class TestIsolationActionAttribute : System.Attribute, ITestAction
    {
        private static readonly HashSet<int> Before = new HashSet<int>();

        public ActionTargets Targets => ActionTargets.Test;

        public void BeforeTest(ITest test)
        {
            Before.Clear();
            foreach (var go in SceneManager.GetActiveScene().GetRootGameObjects()) Before.Add(go.GetInstanceID());
        }

        public void AfterTest(ITest test)
        {
            foreach (var go in SceneManager.GetActiveScene().GetRootGameObjects())
                if (!Before.Contains(go.GetInstanceID())) Object.DestroyImmediate(go);
        }
    }
}
