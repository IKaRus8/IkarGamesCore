using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.Build;

namespace Core.ScreenManager.Editor
{
    /// <summary>
    /// Правило для проектных ресурсов. Чтобы включить проверку перед сборкой Player, объявите публичный
    /// конкретный класс с открытым конструктором без параметров.
    /// </summary>
    /// <example>
    /// <code>
    /// public sealed class UiValidation : IAddressValidationRule
    /// {
    ///     public void Validate(AddressValidationContext context)
    ///     {
    ///         context.Require&lt;PanelSettings&gt;("ui/panel-settings", nameof(UiValidation));
    ///     }
    /// }
    /// </code>
    /// </example>
    public interface IAddressValidationRule
    {
        /// <summary>Проверяет адреса или значения проектных ресурсов и сообщает об ошибках через контекст.</summary>
        void Validate(AddressValidationContext context);
    }

    /// <summary>Выполняет проверки Addressables перед сборкой Player.</summary>
    public sealed class AddressValidation : BuildPlayerProcessor
    {
        /// <inheritdoc />
        public override int callbackOrder => 0;

        /// <inheritdoc />
        public override void PrepareForBuild(BuildPlayerContext buildPlayerContext)
        {
            var types = TypeCache.GetTypesDerivedFrom<IAddressValidationRule>()
                .Where(type => type.IsVisible && type.IsClass && !type.IsAbstract && !type.ContainsGenericParameters)
                .OrderBy(type => type.FullName, StringComparer.Ordinal)
                .ToArray();
            if (types.Length == 0)
                return;

            var rules = new IAddressValidationRule[types.Length];
            for (var i = 0; i < types.Length; i++)
            {
                try
                {
                    rules[i] = (IAddressValidationRule)Activator.CreateInstance(types[i]);
                }
                catch (Exception error)
                {
                    throw new BuildFailedException($"Could not create address validation rule '{types[i].FullName}'. {error.GetBaseException().Message}");
                }
            }

            var errors = Validate(AddressableAssetSettingsDefaultObject.Settings, rules);
            if (errors.Count > 0)
                throw new BuildFailedException("Addressables validation failed." + Environment.NewLine + string.Join(Environment.NewLine, errors));
        }

        /// <summary>Выполняет указанные правила для заданных настроек и возвращает все найденные ошибки.</summary>
        /// <param name="settings">Настройки Addressables выбранного проекта. При null каталог считается пустым.</param>
        /// <param name="rules">Правила проверки ресурсов.</param>
        public static IReadOnlyList<string> Validate(AddressableAssetSettings settings, params IAddressValidationRule[] rules)
        {
            if (rules == null)
                throw new ArgumentNullException(nameof(rules));

            var context = new AddressValidationContext(settings);
            foreach (var rule in rules)
            {
                if (rule == null)
                    throw new ArgumentException("Validation rules cannot contain null.", nameof(rules));

                try
                {
                    rule.Validate(context);
                }
                catch (Exception error)
                {
                    context.ReportError(rule.GetType().FullName, error.Message);
                }
            }

            return context.Errors;
        }
    }
}
