using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using DG.Tweening;
using DG.Tweening.Core;
using DG.Tweening.Plugins.Options;
using JetBrains.Annotations;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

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

        public static Image SetAlpha(
            this Image img,
            float a)
        {
            var color = img.color;

            img.color = new Color(color.r, color.g, color.b, a);

            return img;
        }

        /// <summary>
        /// Tweens a Text's text from one integer to another, with options for thousands separators
        /// </summary>
        /// <param name="fromValue">The value to start from</param>
        /// <param name="endValue">The end value to reach</param>
        /// <param name="duration">The duration of the tween</param>
        /// <param name="addThousandsSeparator">If TRUE (default) also adds thousands separators</param>
        /// <param name="culture">The <see cref="CultureInfo"/> to use (InvariantCulture if NULL)</param>
        public static TweenerCore<int, int, NoOptions> DOCounter(this TMP_Text target, int fromValue, int endValue, float duration, bool addThousandsSeparator = true, CultureInfo culture = null)
        {
            var v = fromValue;
            var min = Math.Min(fromValue, endValue);
            var max = Math.Max(fromValue, endValue);
            var cInfo = !addThousandsSeparator ? null : culture ?? CultureInfo.InvariantCulture;
            var t = DOTween.To(() => v, x =>
            {
                v = Math.Clamp(x, min, max);
                target.text = addThousandsSeparator
                    ? v.ToString("N0", cInfo)
                    : v.ToString();
            }, endValue, duration);
            t.SetTarget(target);
            return t;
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