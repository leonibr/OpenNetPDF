export const cmd = (op: string, values: number[] = [], text: string | null = null) => ({ op, values, text });

export function rectCommands(x: number, y: number, w: number, h: number) {
  return [cmd('move', [x, y]), cmd('line', [x + w, y]), cmd('line', [x + w, y + h]),
    cmd('line', [x, y + h]), cmd('close')];
}
