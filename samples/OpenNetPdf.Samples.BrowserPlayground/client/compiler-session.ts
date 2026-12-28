// Only this message port connects the editor to the opaque-origin frame.
export class CompilerSession extends EventTarget {
  private readonly frame = document.createElement('iframe');
  private readonly channel = new MessageChannel();
  private runtimeReady = false;
  get isReady() { return this.runtimeReady; }
  onmessage?: (event: MessageEvent) => void;

  constructor() {
    super();
    this.channel.port1.onmessage = ({data}: MessageEvent) => {
      if (data?.runtimeReady === true) {
        this.runtimeReady = true;
        return;
      }
      const event = new MessageEvent('message', {data});
      this.dispatchEvent(event);
      this.onmessage?.(event);
    };
    this.frame.hidden = true;
    this.frame.title = 'Sandboxed C# runtime';
    this.frame.sandbox.add('allow-scripts');
    this.frame.src = new URL('./runner.html', import.meta.url).href;
    this.frame.addEventListener('load', () => {
      this.frame.contentWindow?.postMessage('connect', '*', [this.channel.port2]);
    }, {once: true});
    document.body.append(this.frame);
  }

  postMessage(data: string | {request: number; source: string; offset: number}) {
    this.channel.port1.postMessage(data);
  }

  terminate() {
    this.channel.port1.close();
    this.frame.remove();
  }
}
