using Infinigame.Core;
using NUnit.Framework;

namespace Infinigame.Tests
{
    [Category("PlatformServices")]
    public class CloudSlotTests
    {
        // Null is an unknown ancestor. An empty string is a known empty slot.
        [TestCase(null, "old Mac save", "", false, SlotAction.Upload)]
        [TestCase(null, "", "iPhone save", true, SlotAction.Download)]
        [TestCase(null, "legacy", "other legacy", true, SlotAction.Choose)]
        [TestCase(null, "legacy", "", true, SlotAction.Choose)]
        [TestCase("last known", "last known", "", false, SlotAction.Upload)]
        [TestCase("last known", "new", "", false, SlotAction.Upload)]
        [TestCase("old", "", "old", true, SlotAction.Upload)]
        [TestCase("old", "old", "", true, SlotAction.Download)]
        [TestCase("old", "new", "", true, SlotAction.Choose)]
        [TestCase("old", "", "new", true, SlotAction.Choose)]
        [TestCase("old", "same", "same", true, SlotAction.Agree)]
        [TestCase("", "new", "", true, SlotAction.Upload)]
        [TestCase("", "new", "other new", true, SlotAction.Choose)]
        public void ReconcileAnExpedition(string ancestor, string local, string remote, bool recordExists, SlotAction expected)
            => Assert.AreEqual(expected, CloudSlot.Compare(ancestor, local, remote, recordExists));
    }
}
