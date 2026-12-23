namespace APODWallpaper.Tests;

internal static class TestAssert
{
   internal static void True(bool condition, string name)
   {
      if (!condition)
      {
         throw new TestAssertionException("Failed: " + name);
      }
   }

   internal static void Equal<T>(T expected, T actual, string name)
   {
      if (!EqualityComparer<T>.Default.Equals(expected, actual))
      {
         throw new TestAssertionException($"Failed: {name} (expected '{expected}', got '{actual}')");
      }
   }

   internal static TException Expect<TException>(Action action, string name)
      where TException : Exception
   {
      try
      {
         action();
      }
      catch (TException ex)
      {
         return ex;
      }

      throw new TestAssertionException($"Failed: {name} (expected {typeof(TException).Name})");
   }

   internal static async Task<TException> ExpectAsync<TException>(Func<Task> action, string name)
      where TException : Exception
   {
      try
      {
         await action();
      }
      catch (TException ex)
      {
         return ex;
      }

      throw new TestAssertionException($"Failed: {name} (expected {typeof(TException).Name})");
   }
}
