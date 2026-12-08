import { useState, type ReactNode } from 'react'

interface BlurImageProps {
  src:          string
  alt:          string
  placeholder?: string | undefined
  className?:   string
  /** Shown instead of the picture when it cannot be loaded. */
  fallback?:    ReactNode
}

// Pictures load as they come from the menu: nothing in front of them resizes images, so asking
// for size or format variants would only produce broken links.
export function BlurImage({ src, alt, placeholder, className = '', fallback }: BlurImageProps) {
  const [loaded, setLoaded] = useState(false)
  const [failed, setFailed] = useState(false)

  if (failed && fallback !== undefined) return <>{fallback}</>

  return (
    <div className={`relative overflow-hidden bg-light-image-placeholder ${className}`}>
      {placeholder !== undefined && !loaded && (
        <img
          src={placeholder}
          aria-hidden="true"
          alt=""
          className="absolute inset-0 h-full w-full scale-110 object-cover blur-xl"
        />
      )}
      <img
        src={src}
        alt={alt}
        loading="lazy"
        decoding="async"
        onLoad={() => setLoaded(true)}
        onError={() => setFailed(true)}
        className={`h-full w-full object-cover transition-opacity duration-500 ${loaded ? 'opacity-100' : 'opacity-0'}`}
      />
    </div>
  )
}
