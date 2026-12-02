using System;
using System.Threading.Tasks;

namespace 播放器.Core
{
    /// <summary>
    /// 会话草稿的后台写入器（1.37.0）。
    /// <para>
    /// 界面的 1.5 秒计时器负责合并突发变化；这里只保证三件事：
    /// 同一时间最多一个写入者、后到的快照覆盖先到的、关闭时能把最终一份同步写下去。
    /// </para>
    /// <para>
    /// 写入失败只记日志，不抛给界面；草稿是安全网，不该因为它写不进去就挡住播放或关闭。
    /// </para>
    /// </summary>
    public sealed class SessionDraftWriter : IDisposable
    {
        private readonly Action<SessionSnapshot> _write;
        private readonly Action<Exception>? _log;

        private readonly object _gate = new object();
        private readonly object _writeGate = new object();

        private SessionSnapshot? _pending;
        private bool _workerRunning;
        private volatile bool _stopped;

        public SessionDraftWriter(Action<SessionSnapshot> write, Action<Exception>? log = null)
        {
            _write = write ?? throw new ArgumentNullException(nameof(write));
            _log = log;
        }

        /// <summary>排一份最新快照。已有写入者在跑时只替换待写项，不另起线程。</summary>
        public void Schedule(SessionSnapshot snapshot)
        {
            if (snapshot == null) return;

            lock (_gate)
            {
                if (_stopped) return;

                _pending = snapshot;

                if (_workerRunning) return;
                _workerRunning = true;
            }

            Task.Run(Worker);
        }

        /// <summary>丢掉还没开始写的旧快照（换列表 / 恢复快照时用）。</summary>
        public void CancelPending()
        {
            lock (_gate)
            {
                _pending = null;
            }
        }

        /// <summary>停止后台写入；已在写的那一份会写完。</summary>
        public void Stop()
        {
            lock (_gate)
            {
                _stopped = true;
                _pending = null;
            }
        }

        /// <summary>
        /// 停止并同步写最终一份（关闭程序时用）。
        /// <para>
        /// 与后台写入共用一把写锁：要么旧快照先写完、最终这份后写；要么最终这份先写、
        /// 旧快照看到 <c>_stopped</c> 后放弃。不会出现"关闭时又写回旧列表"。
        /// </para>
        /// </summary>
        public void StopAndFlush(SessionSnapshot snapshot)
        {
            Stop();

            lock (_writeGate)
            {
                try
                {
                    _write(snapshot);
                }
                catch (Exception ex)
                {
                    _log?.Invoke(ex);
                }
            }
        }

        /// <summary>
        /// 停止后台写入，等写入锁空出来后执行一次清理（只 Dispose 没 Close 时删草稿）。
        /// <para>和 <see cref="StopAndFlush"/> 一样，保证不会在清理之后又被后台任务写回来。</para>
        /// </summary>
        public void StopAndThen(Action action)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));

            Stop();

            lock (_writeGate)
            {
                action();
            }
        }

        private void Worker()
        {
            while (true)
            {
                SessionSnapshot? next;

                lock (_gate)
                {
                    if (_stopped || _pending == null)
                    {
                        _workerRunning = false;
                        return;
                    }

                    next = _pending;
                    _pending = null;
                }

                lock (_writeGate)
                {
                    // StopAndFlush 可能已经拿到写锁并写了最终版本；这一份旧的就别再盖回去。
                    if (_stopped) continue;

                    try
                    {
                        _write(next);
                    }
                    catch (Exception ex)
                    {
                        _log?.Invoke(ex);
                    }
                }
            }
        }

        public void Dispose() => Stop();
    }
}
