using System;
using System.Collections.Generic;
using System.Linq;

namespace Core.Utilities.Extensions
{
  public static class CollectionExtensions
  {
    public static IEnumerable<T> Where<T>(this T[,] arr, Predicate<T> pred)
    {
      for (var i = 0L; i < arr.GetLongLength(0); ++i)
      {
        for (var j = 0L; j < arr.GetLongLength(1); ++j)
        {
          var item = arr[i, j];
          if (pred(item))
            yield return item;
        }
      }
    }

    /// <summary>
    /// Возвращает новый список, перемешанный по алгоритму Fisher–Yates.
    /// Исходный список не изменяется.
    /// </summary>
    public static List<T> Shuffled<T>(this IList<T> source, System.Random rng = null)
    {
      if (source == null)
      {
        throw new ArgumentNullException(nameof(source));
      }

      rng ??= new System.Random(Guid.NewGuid().GetHashCode());

      var result = new List<T>(source);

      for (int i = result.Count - 1; i > 0; i--)
      {
        int j = rng.Next(0, i + 1);

        (result[i], result[j]) = (result[j], result[i]);
      }

      return result;
    }

    /// <summary>
    /// Перемешивает элементы IEnumerable, возвращая новую коллекцию.
    /// </summary>
    public static IEnumerable<T> Shuffled<T>(this IEnumerable<T> source, System.Random rng = null)
    {
      if (source == null)
      {
        throw new ArgumentNullException(nameof(source));
      }

      rng ??= new System.Random(Guid.NewGuid().GetHashCode());

      var buffer = source.ToList();
      for (int i = buffer.Count - 1; i > 0; i--)
      {
        int j = rng.Next(0, i + 1);

        (buffer[i], buffer[j]) = (buffer[j], buffer[i]);
      }
      return buffer;
    }

    /// <summary>
    /// Старый вариант – перемешивает на месте.
    /// </summary>
    public static void ShuffleInPlace<T>(this IList<T> list, System.Random rng = null)
    {
      if (list == null)
      {
        throw new ArgumentNullException(nameof(list));
      }

      rng ??= new System.Random(Guid.NewGuid().GetHashCode());

      for (int i = list.Count - 1; i > 0; i--)
      {
        int j = rng.Next(0, i + 1);

        (list[i], list[j]) = (list[j], list[i]);
      }
    }

    public static bool IsNullOrEmpty<T>(this T collection)
      where T : System.Collections.IEnumerable
    {
      if (collection == null)
      {
        return true;
      }

      foreach (var item in collection)
      {
        if (item != null)
        {
          return false;
        }
      }

      return true;
    }
  }
}
