/**
 * Timezone utility functions for Indian Standard Time (IST)
 * Ensures consistent Indian timezone handling across the Lambda function
 */

// Indian timezone offset: +05:30
const INDIAN_TIMEZONE_OFFSET = 5.5 * 60 * 60 * 1000; // 5.5 hours in milliseconds

/**
 * Get current date/time in Indian timezone
 */
export function getIndianTime(): Date {
  const utcTime = new Date();
  return new Date(utcTime.getTime() + INDIAN_TIMEZONE_OFFSET);
}

/**
 * Format Indian time as ISO string with +05:30 offset
 */
export function toIndianISOString(date?: Date): string {
  const indianTime = date && date.getTime ? new Date(date.getTime() + INDIAN_TIMEZONE_OFFSET) : getIndianTime();

  const year = indianTime.getUTCFullYear();
  const month = String(indianTime.getUTCMonth() + 1).padStart(2, '0');
  const day = String(indianTime.getUTCDate()).padStart(2, '0');
  const hours = String(indianTime.getUTCHours()).padStart(2, '0');
  const minutes = String(indianTime.getUTCMinutes()).padStart(2, '0');
  const seconds = String(indianTime.getUTCSeconds()).padStart(2, '0');
  const milliseconds = String(indianTime.getUTCMilliseconds()).padStart(3, '0');

  return `${year}-${month}-${day}T${hours}:${minutes}:${seconds}.${milliseconds}+05:30`;
}

/**
 * Convert any date to Indian timezone
 */
export function toIndianTime(date: Date | string): Date {
  const inputDate = typeof date === 'string' ? new Date(date) : date;

  // If the input already includes timezone info, convert it properly
  if (typeof date === 'string' && (date.includes('+') || date.includes('Z'))) {
    // Parse the timezone-aware string and convert to Indian time
    const utcTime = new Date(date);
    return new Date(utcTime.getTime() + INDIAN_TIMEZONE_OFFSET);
  }

  // If no timezone info, assume it's already in Indian time
  return inputDate;
}

/**
 * Format date for display in Indian timezone
 */
export function formatIndianDate(dateString: string, format: string = 'long'): string {
  if (!dateString) {
    return ''; // Return empty string for undefined/null dates
  }

  const indianDate = toIndianTime(dateString);

  if (isNaN(indianDate.getTime())) {
    return dateString; // Return original if invalid
  }

  const options: Intl.DateTimeFormatOptions = {
    timeZone: 'Asia/Kolkata' // Use proper IANA timezone for India
  };

  switch (format) {
    case 'short':
      options.year = 'numeric';
      options.month = 'short';
      options.day = 'numeric';
      break;
    case 'long':
      options.year = 'numeric';
      options.month = 'long';
      options.day = 'numeric';
      break;
    case 'full':
      options.weekday = 'long';
      options.year = 'numeric';
      options.month = 'long';
      options.day = 'numeric';
      break;
    case 'time':
      options.hour = '2-digit';
      options.minute = '2-digit';
      options.timeZoneName = 'short';
      break;
    case 'datetime':
      options.year = 'numeric';
      options.month = 'short';
      options.day = 'numeric';
      options.hour = '2-digit';
      options.minute = '2-digit';
      options.timeZoneName = 'short';
      break;
    case 'iso':
      return toIndianISOString(indianDate);
    case 'relative':
      return getRelativeTime(indianDate);
    default:
      options.year = 'numeric';
      options.month = 'long';
      options.day = 'numeric';
  }

  return indianDate.toLocaleDateString('en-IN', options);
}

/**
 * Get relative time in Indian timezone (e.g., "2 days ago")
 */
function getRelativeTime(date: Date): string {
  const now = getIndianTime();
  const diffInSeconds = Math.floor((now.getTime() - date.getTime()) / 1000);

  if (diffInSeconds < 60) return 'Just now';
  if (diffInSeconds < 3600) return `${Math.floor(diffInSeconds / 60)} minutes ago`;
  if (diffInSeconds < 86400) return `${Math.floor(diffInSeconds / 3600)} hours ago`;
  if (diffInSeconds < 2592000) return `${Math.floor(diffInSeconds / 86400)} days ago`;

  return formatIndianDate(date.toISOString(), 'short');
}