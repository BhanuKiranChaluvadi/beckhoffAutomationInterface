namespace BeckhoffAutomationInterface.Sync
{
    /// <summary>
    /// The version of how bai makes PLC objects in XAE: PouSyncEngine creates the objects and their
    /// members and sends their texts; PlcObjectImport imports stored object files. The object file
    /// store (PlcObjectFileStore) and the sync manifest of a kept project (SyncManifest) are keyed by
    /// it, not by the bai build: a new bai that makes the same objects keeps the stored files and
    /// the manifests, so its first fresh build does not send every object over COM again.
    /// Raise Version when a change can make XAE save other object files from the same source;
    /// PlcObjectFormatTests fails on each change of WriterSources until that decision is made.
    /// </summary>
    static class PlcObjectFormat
    {
        public const int Version = 1;

        public static string Identity => "plc-object-format " + Version;

        /// <summary>The sources (relative to the project folder) whose change can change the object files.</summary>
        internal static readonly string[] WriterSources = { "Sync/PouSyncEngine.cs", "Sync/PlcObjectImport.cs" };
    }
}
