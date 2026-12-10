namespace Wakudori
{
    // 保存先に同じファイルが残っているかを画面に依存せず判定する.
    internal static class SavedFileIdentity
    {
        public static bool Matches(bool exists, long expectedLength, long expectedLastWriteUtcTicks,
            long actualLength, long actualLastWriteUtcTicks)
        {
            return exists && expectedLength == actualLength
                && expectedLastWriteUtcTicks == actualLastWriteUtcTicks;
        }
    }
}
