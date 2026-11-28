import { useCallback, useLayoutEffect, useRef, useState } from 'react';
import { prepareEmgAttachment } from 'api/emg';
import type { EmgPreparedAttachment } from 'ui-component/emg/EmgAttachmentQualityControl';

type Entry = { original: File; result?: EmgPreparedAttachment };

/** The ref is updated synchronously so a submit in the same event cycle sees pending files. */
export default function useAttachmentPreparation(scope: string) {
  const current = useRef<Entry[]>([]);
  const quality = useRef(false);
  const locked = useRef(false);
  const [entries, setEntries] = useState<Entry[]>([]);
  const [originalQuality, setQuality] = useState(false);
  const publish = (next: Entry[]) => {
    current.current = next;
    setEntries(next);
  };
  const reset = useCallback(() => {
    const empty: Entry[] = [];
    current.current = empty;
    setEntries(empty);
    quality.current = false;
    setQuality(false);
  }, []);
  useLayoutEffect(() => {
    reset();
    return () => { current.current = []; };
  }, [scope, reset]);

  const prepare = async (entry: Entry) => {
    const result = await prepareEmgAttachment(entry.original, { preserveOriginal: quality.current });
    // Entry identity is the job token. Removal, reset and quality changes replace it.
    if (!current.current.includes(entry)) return undefined;
    publish(current.current.map(item => item === entry
      ? { ...entry, result: { ...result, sourceName: entry.original.name } } : item));
    return result;
  };
  const select = (files: File[], append = false) => {
    if (locked.current) return Promise.resolve([]);
    const added = files.map(original => ({ original }));
    publish([...(append ? current.current : []), ...added]);
    return Promise.all(added.map(prepare));
  };
  const changeQuality = (value: boolean) => {
    if (locked.current) return;
    quality.current = value;
    setQuality(value);
    void select(current.current.map(entry => entry.original));
  };
  const beginSubmit = () => {
    if (locked.current || entries !== current.current || current.current.some(entry => !entry.result)) return false;
    locked.current = true;
    return true;
  };
  return {
    entries, originalQuality, changeQuality, select, reset, beginSubmit,
    preparing: entries.some(entry => !entry.result),
    endSubmit: () => { locked.current = false; },
    remove: (index: number) => { if (!locked.current) publish(current.current.filter((_, i) => i !== index)); }
  };
}
