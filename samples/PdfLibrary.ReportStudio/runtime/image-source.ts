export function isPngPhoto(data: unknown) {
  return typeof data === 'string' && data.startsWith('iVBORw0KGgo');
}

export function photoUrl(images: Record<string, string>, key: string) {
  if (!Object.hasOwn(images, key)) return '/photos/' + encodeURIComponent(key);
  const data = images[key];
  return 'data:image/' + (isPngPhoto(data) ? 'png' : 'jpeg') + ';base64,' + data;
}
