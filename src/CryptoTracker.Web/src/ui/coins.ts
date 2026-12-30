const eigene: Record<string, string> = {
  BTC: 'btc', ETH: 'eth', IOTA: 'iota', BNB: 'bnb', SOL: 'sol', XRP: 'xrp', ADA: 'ada',
  USDT: 'stabil', USDC: 'stabil', BUSD: 'stabil', FDUSD: 'stabil',
}

/** Jeder Coin hat überall dieselbe Farbe; seltene teilen sich ein Grau. */
export const coinFarbe = (symbol: string) => `var(--coin-${eigene[symbol] ?? 'andere'})`
