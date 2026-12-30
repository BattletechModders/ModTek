using System;
using System.Data;
using BattleTech.Data;

namespace ModTek.Features.Manifest.Patches;

/// <summary>
/// Saves the in-memory database in one transaction: the game copies every table on its own, each with its own disk commit.
/// </summary>
[HarmonyPatch(typeof(MetadataDatabase))]
internal static class MetadataDatabase_SaveTransaction_Patch
{
    private static IDbConnection s_activeTransactionConnection;

    public static bool Prepare()
    {
        return ModTek.Enabled;
    }

    [HarmonyPatch(nameof(MetadataDatabase.AttachDiskDBToInMemoryDB))]
    [HarmonyPostfix]
    public static void AttachDiskDBToInMemoryDB_Postfix(MetadataDatabase __instance)
    {
        var conn = __instance.inMemoryDB;
        if (conn == null)
        {
            return;
        }

        try
        {
            Execute(conn, "BEGIN TRANSACTION");
            s_activeTransactionConnection = conn;
        }
        catch (Exception e)
        {
            s_activeTransactionConnection = null;
            Log.Main.Warning?.Log("Couldn't begin a transaction, the database is copied statement by statement", e);
        }
    }

    // A failed COMMIT (e.g. disk full) must throw: the caller would otherwise replace the database with an incomplete copy.
    [HarmonyPatch(nameof(MetadataDatabase.DetachMDDFromInMemoryDB))]
    [HarmonyPrefix]
    public static void DetachMDDFromInMemoryDB_Prefix(MetadataDatabase __instance)
    {
        if (IsInTransaction(__instance))
        {
            Execute(__instance.inMemoryDB, "COMMIT");
            s_activeTransactionConnection = null;
        }
    }

    [HarmonyPatch(nameof(MetadataDatabase.WriteInMemoryDBToDisk))]
    [HarmonyFinalizer]
    public static void WriteInMemoryDBToDisk_Finalizer(MetadataDatabase __instance, Exception __exception)
    {
        if (__exception == null || !IsInTransaction(__instance))
        {
            return;
        }

        s_activeTransactionConnection = null;
        try
        {
            Execute(__instance.inMemoryDB, "ROLLBACK");
        }
        catch (Exception)
        {
            // SQLite already rolled back by itself on errors such as disk full
        }
    }

    private static bool IsInTransaction(MetadataDatabase database)
    {
        return s_activeTransactionConnection != null && ReferenceEquals(s_activeTransactionConnection, database.inMemoryDB);
    }

    private static void Execute(IDbConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
