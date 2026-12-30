using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Core.Utilities.Extensions
{
  public static class UnityCollectionExtensions
  {
    public static T RandomElement<T>(this IReadOnlyList<T> list) => list[UnityEngine.Random.Range(0, list.Count)];
    public static T RandomElement<T>(this IEnumerable<T> list) => list.ToList().RandomElement();

    public static IEnumerable<Vector2Int> Rotate90Deg(this IEnumerable<Vector2Int> positions) =>
      positions.Select(p => new Vector2Int(p.y, -p.x));

    public static IEnumerable<Vector2Int> Rotate90Deg(this IEnumerable<Vector2Int> positions, int rotation)
    {
      switch (rotation)
      {
        case 0: return positions;
        case 1: return positions.Select(p => new Vector2Int(p.y, -p.x));
        case 2: return positions.Select(p => new Vector2Int(-p.x, -p.y));
        case 3: return positions.Select(p => new Vector2Int(-p.y, p.x));
        default: throw new ArgumentOutOfRangeException(nameof(rotation), rotation, null);
      }
    }
  }
}
