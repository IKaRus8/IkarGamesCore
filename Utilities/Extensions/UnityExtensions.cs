using System;
using System.Runtime.CompilerServices;
using JetBrains.Annotations;
using UnityEngine;

namespace Core.Utilities.Extensions
{
    public static class UnityExtensions
    {
        [ContractAnnotation("nullable:null => halt")]
        public static void CheckNotNull<T>(
            [CanBeNull] this T nullable,
            [CallerMemberName] string objName = "")
            where T : class
        {
            if (nullable == null)
            {
                throw CreateNullException(objName);
            }
        }

        [ContractAnnotation("collection:null => halt")]
        public static void CheckSelfAndItemsNotNullOrEmpty<T>(
            [CanBeNull] this T collection,
            [CallerMemberName] string objName = "")
            where T : System.Collections.ICollection
        {
            if (collection == null)
            {
                throw CreateNullException(objName);
            }

            if (collection.Count == 0)
            {
                throw CreateNullException(objName);
            }

            foreach (var item in collection)
            {
                if (item == null)
                {
                    throw CreateNullException(objName);
                }
            }
        }

        public static T ThrowIfNull<T>(
            [CanBeNull] this T obj,
            [CallerMemberName] string objName = "")
        {
            if (obj == null)
            {
                throw CreateNullException($"{objName}");
            }

            return obj;
        }

        private static Exception CreateNullException(string memberName)
        {
            return new InvalidOperationException($"Expected nullable (in {memberName} method) to have value");
        }

        public static Vector2Int Rotate90Deg(this Vector2Int v) =>  new(v.y, -v.x);
        public static Vector2Int Rotate90Deg(this Vector2Int v, int rotations)
        {
            rotations %= 4;
            switch (rotations)
            {
                case 0:
                    return v;
                case 1:
                    return new Vector2Int(v.y, -v.x);
                case 2:
                    return new Vector2Int(-v.x, -v.y);
                case 3:
                    return new Vector2Int(-v.y, v.x);
                default:
                    throw new ArgumentOutOfRangeException(nameof(rotations), rotations, null);
            }
        }
    }
}