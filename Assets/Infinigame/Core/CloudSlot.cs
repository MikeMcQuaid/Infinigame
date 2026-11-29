namespace Infinigame.Core
{
    public enum SlotAction { Agree, Upload, Download, Choose }

    public static class CloudSlot
    {
        public static SlotAction Compare(string ancestor, string local, string remote, bool recordExists)
        {
            if (local == remote) return SlotAction.Agree;
            // Our deletions leave a record. A missing record can be a fresh or reset database.
            if (!recordExists) return SlotAction.Upload;
            if (ancestor == local || ancestor == null && local == "") return SlotAction.Download;
            if (ancestor == remote) return SlotAction.Upload;
            return SlotAction.Choose;
        }
    }
}
