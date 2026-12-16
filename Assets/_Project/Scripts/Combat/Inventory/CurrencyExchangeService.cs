using Eldoria.Core;

namespace Eldoria.Combat.Inventory
{
    public enum CurrencyExchangeKind
    {
        AshToEmber = 0,
        EmberToAsh = 1,
        EmberToSparks = 2,
        SparksToEmber = 3
    }

    /// <summary>
    /// Hub Material Exchange service allowing two-way crafting conversion between
    /// Ash Shards, Unstable Ember, and Ember Sparks.
    /// </summary>
    public static class CurrencyExchangeService
    {
        public const int AshPerEmberBundle = 50;
        public const int EmberPerAshBundle = 5;

        public const int EmberPerAshRefundBundle = 5;
        public const int AshPerEmberRefundBundle = 40;

        public const int EmberPerSpark = 100;
        public const int SparksPerEmberBundle = 1;

        public const int SparksPerEmberRefund = 1;
        public const int EmberPerSparkRefund = 80;

        public static void GetRate(
            CurrencyExchangeKind kind,
            out CurrencyType fromCurrency,
            out int fromAmount,
            out CurrencyType toCurrency,
            out int toAmount)
        {
            switch (kind)
            {
                case CurrencyExchangeKind.AshToEmber:
                    fromCurrency = CurrencyType.AshShards;
                    fromAmount = AshPerEmberBundle;
                    toCurrency = CurrencyType.UnstableEmber;
                    toAmount = EmberPerAshBundle;
                    break;
                case CurrencyExchangeKind.EmberToAsh:
                    fromCurrency = CurrencyType.UnstableEmber;
                    fromAmount = EmberPerAshRefundBundle;
                    toCurrency = CurrencyType.AshShards;
                    toAmount = AshPerEmberRefundBundle;
                    break;
                case CurrencyExchangeKind.EmberToSparks:
                    fromCurrency = CurrencyType.UnstableEmber;
                    fromAmount = EmberPerSpark;
                    toCurrency = CurrencyType.EmberSparks;
                    toAmount = SparksPerEmberBundle;
                    break;
                default:
                    fromCurrency = CurrencyType.EmberSparks;
                    fromAmount = SparksPerEmberRefund;
                    toCurrency = CurrencyType.UnstableEmber;
                    toAmount = EmberPerSparkRefund;
                    break;
            }
        }

        public static bool CanExchange(CurrencyExchangeKind kind, PlayerWallet wallet, int multiplier = 1)
        {
            if (wallet == null || multiplier < 1) return false;
            GetRate(kind, out CurrencyType fromCurrency, out int fromAmount, out _, out _);
            return wallet.Get(fromCurrency) >= fromAmount * multiplier;
        }

        public static bool CanExchange(CurrencyExchangeKind kind, WalletData wallet, int multiplier = 1)
        {
            if (wallet == null || multiplier < 1) return false;
            GetRate(kind, out CurrencyType fromCurrency, out int fromAmount, out _, out _);
            return wallet.Get(fromCurrency) >= fromAmount * multiplier;
        }

        public static bool TryExchange(CurrencyExchangeKind kind, PlayerWallet wallet, int multiplier = 1)
        {
            if (!CanExchange(kind, wallet, multiplier)) return false;
            GetRate(kind, out CurrencyType fromCurrency, out int fromAmount, out CurrencyType toCurrency, out int toAmount);
            if (!wallet.TrySpend(fromCurrency, fromAmount * multiplier)) return false;
            wallet.Add(toCurrency, toAmount * multiplier);
            return true;
        }

        public static bool TryExchange(CurrencyExchangeKind kind, WalletData wallet, int multiplier = 1)
        {
            if (!CanExchange(kind, wallet, multiplier)) return false;
            GetRate(kind, out CurrencyType fromCurrency, out int fromAmount, out CurrencyType toCurrency, out int toAmount);
            if (!wallet.TrySpend(fromCurrency, fromAmount * multiplier)) return false;
            wallet.Add(toCurrency, toAmount * multiplier);
            return true;
        }
    }
}
