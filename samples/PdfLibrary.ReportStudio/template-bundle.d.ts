export type TemplateBundle = {project: object; schema: object; sample: object};

export const maxTemplateBundleBytes: number;
export function packTemplateBundle(files: TemplateBundle): Promise<Uint8Array<ArrayBuffer>>;
export function projectFromBundle(bytes: Uint8Array): Promise<unknown>;
