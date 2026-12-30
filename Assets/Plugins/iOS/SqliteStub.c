// MobileUO: iOS builds use the SQLite built into iOS. It lacks this Windows-only function, which the
// SQLite provider still refers to. Nothing calls it on iOS; 21 is SQLITE_MISUSE.
int sqlite3_win32_set_directory8(unsigned long type, const char *value) { return 21; }

// Apple leaves extension loading out of iOS's SQLite. TazUO never uses it, so report an error (SQLITE_ERROR).
int sqlite3_enable_load_extension(void *db, int onoff)
{
    return 1;
}
