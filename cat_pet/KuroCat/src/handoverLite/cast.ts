import type { CatSkinConfig } from '../catSkins';

export const castIds = ['black', 'siamese', 'ragdoll', 'orange-tabby', 'calico', 'tuxedo'] as const;
export type CastId = (typeof castIds)[number];
export const castContact = .72;
export const castDuration = 5;

// The atlas has exactly six columns. Keep the identity of the performer
// separate from the motion/pose assets it uses.
const customRigs = { nannan: 'ragdoll', ruyi: 'tuxedo', jinbao: 'siamese', paopao: 'orange-tabby' } as const;
export type CustomCastId = keyof typeof customRigs;
export type PerformerId = CastId | CustomCastId;

export function isCustomPerformer(id: string): id is CustomCastId {
  return Object.prototype.hasOwnProperty.call(customRigs, id);
}

export function rigFor(id: PerformerId): CastId {
  return isCustomPerformer(id) ? customRigs[id] : id;
}

export function isCastSkin(skin: CatSkinConfig | null | undefined): skin is CatSkinConfig & { id: PerformerId } {
  return !!skin && (skin.id === 'paopao' ? skin.builtin === true : isCustomPerformer(skin.id) ||
    (skin.builtin === true && castIds.some(id => id === skin.id)));
}
