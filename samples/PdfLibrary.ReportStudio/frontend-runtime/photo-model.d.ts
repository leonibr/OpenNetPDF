export type RecordPhotoBinding = {tableId: string; columnId: string};
export type PhotoCommand = {op: string; text?: string | null; values: number[]};
export type PhotoCrop = {frame: number[]; placement?: number[]; aspect: number; zoom: number;
  focusX: number; focusY: number; fit: 'contain' | 'cover'; mask: string; outline: PhotoCommand[]};
export type PhotoItem = {
  id: string;
  kind: string;
  locked?: boolean;
  name: string;
  commands: PhotoCommand[];
  crop?: PhotoCrop;
  hidden?: boolean;
  children?: PhotoItem[];
  recordPhoto?: RecordPhotoBinding;
  templateImage?: string;
};
export type PhotoPage = {
  name: string;
  items: PhotoItem[];
  repeatRecord?: {tableId: string; row: number};
  repeatFor?: {tableId: string};
};
export type PhotoReport = {
  pages: PhotoPage[];
  masters?: PhotoPage[];
  graphics?: PhotoPage[];
  tables: Record<string, {columns: {id: string; calculation?: unknown}[]; rows: string[][]}>;
  images: Record<string, string>;
  imageNames?: Record<string, string>;
};
export type PhotoSize = {width: number; height: number};
export type PhotoUse = {
  owner: PhotoPage;
  entry: PhotoItem;
  command: PhotoCommand;
  trail: string[];
  location: string;
  shown: boolean;
  parentLocked: boolean;
};
export type LibraryAsset = {
  url: string;
  name: string;
  key: string;
  sample: boolean;
  uses: PhotoUse[];
  recordUses: {owner: PhotoPage; entry: PhotoItem}[];
};
export type UploadedPhoto = PhotoSize & {name: string; data: string};
