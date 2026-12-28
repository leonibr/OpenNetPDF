import type { CompilerSession } from './compiler-session.js';
import * as monaco from 'monaco-editor/editor/editor.api.js';
import 'monaco-editor/languages/definitions/csharp/register.js';
import 'monaco-editor/editor/contrib/bracketMatching/browser/bracketMatching.js';
import 'monaco-editor/editor/contrib/clipboard/browser/clipboard.js';
import 'monaco-editor/editor/contrib/comment/browser/comment.js';
import 'monaco-editor/editor/contrib/find/browser/findController.js';
import 'monaco-editor/editor/contrib/hover/browser/hoverContribution.js';
import 'monaco-editor/editor/contrib/snippet/browser/snippetController2.js';
import 'monaco-editor/editor/contrib/suggest/browser/suggestController.js';
import '../node_modules/monaco-editor/esm/vs/base/browser/ui/codicons/codicon/codicon.css';

globalThis.MonacoEnvironment = {
  getWorker: () => new Worker('./editor.worker.js', {type: 'module'}),
};

monaco.editor.defineTheme('harbor', {
  base: 'vs-dark', inherit: true,
  rules: [
    {token: 'comment', foreground: '91A9BF', fontStyle: 'italic'},
    {token: 'keyword', foreground: '93BAFF'},
    {token: 'number', foreground: 'F9B687'},
    {token: 'string', foreground: '8BE5CA'},
    {token: 'identifier', foreground: 'E0EDFA'},
  ],
  colors: {
    'editor.background': '#102338', 'editor.foreground': '#E0EDFA',
    'editor.lineHighlightBackground': '#19344C', 'editorLineNumber.foreground': '#7994AE',
    'editorLineNumber.activeForeground': '#B9D8F5', 'editor.selectionBackground': '#325478',
    'editorSuggestWidget.background': '#152E46', 'editorSuggestWidget.selectedBackground': '#27536F',
  },
});

export const editor = monaco.editor.create(document.querySelector<HTMLElement>('#source')!, {
  language: 'csharp', theme: 'harbor', ariaLabel: 'Example.cs C# editor',
  automaticLayout: true, minimap: {enabled: false}, scrollBeyondLastLine: false,
  fontFamily: 'Consolas, "Liberation Mono", monospace', fontSize: 14, lineHeight: 22,
  lineNumbersMinChars: 3, tabSize: 4, padding: {top: 12, bottom: 12},
  wordBasedSuggestions: 'off', quickSuggestions: false, suggestOnTriggerCharacters: true,
  suggest: {showInlineDetails: true}, fixedOverflowWidgets: true,
  stickyScroll: {enabled: false}, folding: false, overviewRulerLanes: 0,
  unicodeHighlight: {ambiguousCharacters: false}, renderWhitespace: 'none',
});

const kinds: Record<string, monaco.languages.CompletionItemKind> = {
  Method: monaco.languages.CompletionItemKind.Method, Property: monaco.languages.CompletionItemKind.Property,
  Field: monaco.languages.CompletionItemKind.Field, NamedType: monaco.languages.CompletionItemKind.Class,
  Namespace: monaco.languages.CompletionItemKind.Module,
};

let sequence = 0;
export function enableSuggestions(getCompiler: () => CompilerSession) {
  monaco.languages.registerCompletionItemProvider('csharp', {
    triggerCharacters: ['.'],
    async provideCompletionItems(model, position, _, token) {
      if (model.getValueLength() > 16_384) return;
      const code = model.getValue();
      const offset = model.getOffsetAt(position);
      const word = model.getWordUntilPosition(position);
      const range = new monaco.Range(position.lineNumber, word.startColumn, position.lineNumber, word.endColumn);
      const compiler = getCompiler();
      const request = ++sequence;
      const symbols = await new Promise<string[]>(resolve => {
        const done = (items: string[]) => {
          clearTimeout(timeout);
          compiler.removeEventListener('message', receive);
          cancellation.dispose();
          resolve(items);
        };
        const receive = (event: Event) => {
          const {data} = event as MessageEvent;
          if (data.request === request) done(data.symbols);
        };
        const timeout = window.setTimeout(() => done([]), compiler.isReady ? 15000 : 45000);
        const cancellation = token.onCancellationRequested(() => done([]));
        compiler.addEventListener('message', receive);
        compiler.postMessage({request, source: code, offset});
      });
      if (token.isCancellationRequested || model.isDisposed()) return;
      // Keep typed prefixes while the first Roslyn request initializes the runtime.
      const updated = model.getValue();
      const growth = updated.length - code.length;
      if (growth < 0 || !updated.startsWith(code.slice(0, offset)) ||
          updated.slice(offset + growth) !== code.slice(offset) ||
          !/^\w*$/.test(updated.slice(offset, offset + growth))) return;
      const suggestions: monaco.languages.CompletionItem[] = [];
      for (let i = 0; i < symbols.length; i += 3) {
        const [name, type, signature] = symbols.slice(i, i + 3);
        const parameters = signature.indexOf('(');
        suggestions.push({
          label: {label: name, detail: parameters < 0 ? '' : signature.slice(parameters)},
          detail: signature, insertText: name, range,
          kind: kinds[type] ?? monaco.languages.CompletionItemKind.Variable,
        });
      }
      return {suggestions};
    },
  });
}

export function diagnostics(message = '') {
  const model = editor.getModel()!;
  const markers: monaco.editor.IMarkerData[] = [];
  for (const match of message.matchAll(/Example\.cs\((\d+),(\d+)\): error (CS\d+): ([^\n]+)/g)) {
    const lineNumber = Math.min(Number(match[1]), model.getLineCount());
    const column = Math.min(Number(match[2]), model.getLineMaxColumn(lineNumber));
    const word = model.getWordAtPosition({lineNumber, column});
    markers.push({
      severity: monaco.MarkerSeverity.Error, message: match[3] + ': ' + match[4],
      startLineNumber: lineNumber, endLineNumber: lineNumber,
      startColumn: word?.startColumn ?? column, endColumn: word?.endColumn ?? column + 1,
    });
  }
  monaco.editor.setModelMarkers(model, 'roslyn', markers);
}
