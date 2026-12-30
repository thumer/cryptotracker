import { datum, datumUhrzeit } from '../../ui/format.ts'

export const formatDate = datum
export const formatDateTime = datumUhrzeit

const time = new Intl.DateTimeFormat('de-AT', { timeStyle: 'short' })
export const formatTime = (value: string) => time.format(new Date(value))
