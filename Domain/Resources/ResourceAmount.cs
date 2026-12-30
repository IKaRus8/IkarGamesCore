namespace Core.Resources
{
    /// <summary>Правила представимости количества ресурса.</summary>
    public static class ResourceAmount
    {
        private const double FractionalRelativeTolerance = 1e-5;

        /// <summary>Проверяет относительную погрешность представления дробного количества.</summary>
        public static bool IsWithinFractionalTolerance(double absoluteError, double amount) =>
            absoluteError <= amount * FractionalRelativeTolerance;
    }
}
