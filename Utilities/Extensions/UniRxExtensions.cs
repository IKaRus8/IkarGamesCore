using System;
using System.Collections.Generic;
using UniRx;

namespace Core.Utilities.Extensions
{
    public static class UniRxExtensions
    {
        public static IObservable<IReadOnlyList<T>> ObserveCollectionChanged<T>(this ReactiveCollection<T> collection)
        {
            if (collection == null)
            {
                collection = new ReactiveCollection<T>();
            }

            return Observable.Merge(
                    collection.ObserveAdd().AsUnitObservable(),
                    collection.ObserveRemove().AsUnitObservable(),
                    collection.ObserveReplace().AsUnitObservable(),
                    collection.ObserveReset()
                )
                .Select(_ => (IReadOnlyList<T>) collection);
        }
    }
}