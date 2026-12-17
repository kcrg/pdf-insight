import { IconMoon, IconSun } from "@tabler/icons-react";
import { useLayoutEffect, useState, useSyncExternalStore } from "react";

type Theme = "light" | "dark";
const storageKey = "pdf-insight.theme";
const darkQuery = "(prefers-color-scheme: dark)";

function subscribe(listener: () => void) {
  const media = window.matchMedia(darkQuery);
  media.addEventListener("change", listener);
  return () => media.removeEventListener("change", listener);
}

function prefersDark() {
  return window.matchMedia(darkQuery).matches;
}

function readTheme(): Theme | null {
  try {
    const saved = window.localStorage.getItem(storageKey);
    return saved === "light" || saved === "dark" ? saved : null;
  } catch {
    return null;
  }
}

export function ThemeToggle() {
  const [preference, setPreference] = useState(readTheme);
  const systemDark = useSyncExternalStore(subscribe, prefersDark);
  const theme = preference ?? (systemDark ? "dark" : "light");
  const nextTheme = theme === "dark" ? "light" : "dark";

  useLayoutEffect(() => {
    document.documentElement.dataset.theme = theme;
  }, [theme]);

  function toggle() {
    setPreference(nextTheme);
    try {
      window.localStorage.setItem(storageKey, nextTheme);
    } catch {
      // The current page can still change its appearance when storage is unavailable.
    }
  }

  return (
    <button
      type="button"
      className="button icon-button"
      aria-label={"Switch to " + nextTheme + " theme"}
      title={"Switch to " + nextTheme + " theme"}
      onClick={toggle}
    >
      {theme === "dark" ? (
        <IconSun aria-hidden="true" />
      ) : (
        <IconMoon aria-hidden="true" />
      )}
    </button>
  );
}
