import { X } from 'lucide-react'
import { useEffect, useId, useRef, type ReactNode } from 'react'
import { cx } from '../../ui/cx.ts'

/**
 * A window on top of the page, using the browser's own dialog: focus stays inside, Escape and a click
 * beside it close it, and focus returns to where it came from. Render it only while it should be open.
 */
export function Dialog({ title, description, onClose, children }: { title: string; description?: ReactNode; onClose: () => void; children: ReactNode }) {
  const dialog = useRef<HTMLDialogElement>(null)
  const id = useId()

  useEffect(() => {
    const element = dialog.current
    element?.showModal()
    // Typing can start right away; without a field the focus stays where the browser puts it.
    element?.querySelector<HTMLElement>('input:not([hidden])')?.focus()
    return () => element?.close()
  }, [])

  return (
    <dialog
      ref={dialog}
      aria-labelledby={`${id}-title`}
      aria-describedby={description ? `${id}-description` : undefined}
      onCancel={(event) => {
        // The page decides; it closes the dialog by no longer rendering it.
        event.preventDefault()
        onClose()
      }}
      onMouseDown={(event) => {
        // Only the backdrop itself counts as the dialog element; everything visible is in the box below.
        if (event.target === event.currentTarget) onClose()
      }}
      className="m-auto max-h-[calc(100dvh-2rem)] w-[calc(100%-2rem)] max-w-lg overflow-y-auto rounded-card border border-line bg-surface p-0 text-ink shadow-2xl backdrop:bg-overlay"
    >
      <div className="p-5 sm:p-6">
        <div className="flex items-start justify-between gap-4">
          <h2 id={`${id}-title`} className="pt-1.5 leading-snug [overflow-wrap:anywhere]">{title}</h2>
          <button type="button" aria-label="Schließen" onClick={onClose} className="grid size-11 shrink-0 place-items-center rounded-control text-ink-muted hover:bg-sunken hover:text-ink">
            <X aria-hidden="true" className="size-5" />
          </button>
        </div>
        {description ? <p id={`${id}-description`} className="mt-2 text-ink-muted [overflow-wrap:anywhere]">{description}</p> : null}
        <div className="mt-5">{children}</div>
      </div>
    </dialog>
  )
}

/** The row of buttons that ends a dialog: the main action on the right, on a phone full width. */
export function DialogActions({ children, className }: { children: ReactNode; className?: string }) {
  return <div className={cx('mt-6 flex flex-wrap justify-end gap-2 max-sm:[&>button]:flex-1', className)}>{children}</div>
}
